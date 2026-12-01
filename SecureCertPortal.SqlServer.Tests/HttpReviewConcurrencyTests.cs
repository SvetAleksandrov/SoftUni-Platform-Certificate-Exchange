namespace SecureCertPortal.SqlServer.Tests;

using System.Net;
using System.Net.Http;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SoftUni_Platform_Certificate_Exchange.Controllers;
using SoftUni_Platform_Certificate_Exchange.Data;
using SoftUni_Platform_Certificate_Exchange.Models;
using Testcontainers.MsSql;
using Xunit;

// Реални паралелни HTTP POST заявки срещу MVC и временен SQL Server.
// Тук тестваме бизнес транзакцията, а не реалните Identity cookies.
public sealed class HttpReviewConcurrencyTests
{
    [Theory]
    [InlineData(false)] // Двама Admin: Approve срещу Reject
    [InlineData(true)]  // Двама Admin: двоен Approve
    public async Task ParallelReview_ExactlyOneDecisionAndAudit(bool sameDecision)
    {
        await using var container = new MsSqlBuilder(
            "mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04")
            .Build();
        await container.StartAsync();

        var connectionString = container.GetConnectionString();
        int certificateId;

        // Подготвяме отделна SQL Server база с истинските EF миграции.
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connectionString).Options;

        await using (var seed = new ApplicationDbContext(options))
        {
            await seed.Database.MigrateAsync();
            var organization = new Organization
            {
                Name = "Concurrent Review Organization",
                IsActive = true
            };
            seed.Organizations.Add(organization);
            await seed.SaveChangesAsync();

            var certificate = new CertificateSubmission
            {
                OrganizationId = organization.Id,
                UploadedByUserId = "client",
                TargetHostname = "concurrent.example.test",
                Status = CertificateStatus.Submitted
            };
            seed.CertificateSubmissions.Add(certificate);
            await seed.SaveChangesAsync();
            certificateId = certificate.Id;
        }

        // TestServer изпълнява истинския Controller и EF Core логиката.
        // Отделни HttpClient-и представляват двама администратора.
        using var factory = new SqlServerReviewWebFactory(connectionString);
        using var adminA = CreateAdmin(factory, "review-admin-a");
        using var adminB = CreateAdmin(factory, "review-admin-b");

        string route = $"/Certificates/Review/{certificateId}";
        var tokenA = await GetAntiForgeryTokenAsync(adminA, route);
        var tokenB = await GetAntiForgeryTokenAsync(adminB, route);

        // Двете заявки започват едновременно. Само едната има право
        // да премине от Submitted към финален статус.
        var approve = PostReviewAsync(adminA, route, tokenA, certificateId,
            "0", "Approved by admin A");
        var other = PostReviewAsync(adminB, route, tokenB, certificateId,
            sameDecision ? "0" : "1",
            sameDecision ? "Approved by admin B" : "Rejected by admin B");

        var responses = await Task.WhenAll(approve, other);
        using var firstResponse = responses[0];
        using var secondResponse = responses[1];

        // Успех: 302 към Details. Загубилата заявка: HTTP 409.
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Redirect));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));

        // Четем състоянието чрез нов DbContext след двете заявки.
        await using var verify = new ApplicationDbContext(options);
        var savedCertificate = await verify.CertificateSubmissions
            .AsNoTracking().SingleAsync(c => c.Id == certificateId);
        var review = await verify.CertificateReviews
            .AsNoTracking().SingleAsync(r => r.CertificateSubmissionId == certificateId);
        var audit = await verify.CertificateAuditEvents
            .AsNoTracking().SingleAsync(e => e.CertificateSubmissionId == certificateId);

        Assert.Contains(review.ReviewedByUserId,
            new[] { "review-admin-a", "review-admin-b" });
        Assert.Equal(review.ReviewedByUserId, audit.PerformedByUserId);

        var expectedStatus = review.Decision == CertificateReviewDecision.Approved
            ? CertificateStatus.Approved : CertificateStatus.Rejected;
        var expectedEvent = review.Decision == CertificateReviewDecision.Approved
            ? CertificateAuditEventType.Approved
            : CertificateAuditEventType.Rejected;

        Assert.Equal(expectedStatus, savedCertificate.Status);
        Assert.Equal(expectedEvent, audit.EventType);
        Assert.Equal(1, await verify.CertificateReviews.CountAsync());
        Assert.Equal(1, await verify.CertificateAuditEvents.CountAsync());
    }

    [Fact]
    public async Task OrganizationEdit_StaleForm_IsRejectedWith409()
    {
        await using var container = new MsSqlBuilder(
            "mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04").Build();
        await container.StartAsync();

        var cs = container.GetConnectionString();
        int id;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(cs).Options;

        await using (var seed = new ApplicationDbContext(options))
        {
            await seed.Database.MigrateAsync();
            var organization = new Organization
            { Name = "Original Organization", IsActive = true };
            seed.Organizations.Add(organization);
            await seed.SaveChangesAsync();
            id = organization.Id;
        }

        using var factory = new SqlServerReviewWebFactory(cs);
        using var admin = CreateAdmin(factory, "review-admin-a");
        var path = $"/Organizations/Edit/{id}";

        // Admin A отваря формата и запазва старата RowVersion.
        var (token, version) = await GetVersionedEditFormAsync(admin, path);

        // Admin B редактира същата организация през друг DbContext.
        await using (var other = new ApplicationDbContext(options))
        {
            var org = await other.Organizations.SingleAsync(o => o.Id == id);
            org.Name = "Saved by Admin B";
            await other.SaveChangesAsync();
        }

        // Admin A натиска Save върху старата форма.
        using var post = await admin.PostAsync(path,
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["Id"] = id.ToString(),
                ["RowVersion"] = version,
                ["Name"] = "Outdated value from Admin A",
                ["IsActive"] = "true"
            }));
        Assert.Equal(HttpStatusCode.Conflict, post.StatusCode);

        await using var verify = new ApplicationDbContext(options);
        Assert.Equal("Saved by Admin B",
            (await verify.Organizations.AsNoTracking()
                .SingleAsync(o => o.Id == id)).Name);
    }

    [Fact]
    public async Task CertificateEdit_StaleForm_IsRejectedWith409()
    {
        await using var container = new MsSqlBuilder(
            "mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04").Build();
        await container.StartAsync();

        var cs = container.GetConnectionString();
        int id;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(cs).Options;

        await using (var seed = new ApplicationDbContext(options))
        {
            await seed.Database.MigrateAsync();
            var organization = new Organization
            { Name = "Certificate Edit Organization", IsActive = true };
            seed.Organizations.Add(organization);
            await seed.SaveChangesAsync();

            var certificate = new CertificateSubmission
            {
                OrganizationId = organization.Id,
                UploadedByUserId = "client",
                TargetHostname = "edit.example.test",
                Description = "Original",
                Status = CertificateStatus.Submitted
            };
            seed.CertificateSubmissions.Add(certificate);
            await seed.SaveChangesAsync();
            id = certificate.Id;
        }

        using var factory = new SqlServerReviewWebFactory(cs);
        using var admin = CreateAdmin(factory, "review-admin-b");
        var path = $"/Certificates/Edit/{id}";

        // Отваряме Edit страницата, след което някой друг я редактира.
        var (token, version) = await GetVersionedEditFormAsync(admin, path);

        await using (var other = new ApplicationDbContext(options))
        {
            var cert = await other.CertificateSubmissions.SingleAsync(c => c.Id == id);
            cert.Description = "New description from another editor";
            await other.SaveChangesAsync();
        }

        using var post = await admin.PostAsync(path,
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["Id"] = id.ToString(),
                ["RowVersion"] = version,
                ["Description"] = "Old description from stale page"
            }));
        Assert.Equal(HttpStatusCode.Conflict, post.StatusCode);

        await using var verify = new ApplicationDbContext(options);
        Assert.Equal("New description from another editor",
            (await verify.CertificateSubmissions.AsNoTracking()
                .SingleAsync(c => c.Id == id)).Description);
    }

    // Връщаме скритата версия и CSRF от истинската Razor форма.
    private static async Task<(string Token, string Version)> GetVersionedEditFormAsync(
        HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();

        var token = Regex.Match(html,
            @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");
        var version = Regex.Match(html,
            @"name=""RowVersion""[^>]*value=""([^""]+)""");
        Assert.True(token.Success, "Anti-Forgery token missing from Edit form.");
        Assert.True(version.Success, "RowVersion hidden input missing from Edit form.");

        return (
            WebUtility.HtmlDecode(token.Groups[1].Value),
            WebUtility.HtmlDecode(version.Groups[1].Value));
    }

    private static HttpClient CreateAdmin(
        SqlServerReviewWebFactory factory, string userId)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });
        client.DefaultRequestHeaders.Add("X-Test-User", userId);
        return client;
    }

    private static async Task<string> GetAntiForgeryTokenAsync(
        HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();

        var match = Regex.Match(html,
            @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");

        Assert.True(match.Success, "Anti-Forgery token missing from Review form.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static Task<HttpResponseMessage> PostReviewAsync(
        HttpClient client, string path, string token, int certificateId,
        string decision, string comment)
    {
        var values = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["CertificateSubmissionId"] = certificateId.ToString(),
            ["Decision"] = decision,
            ["Comment"] = comment
        };
        return client.PostAsync(path, new FormUrlEncodedContent(values));
    }

    private sealed class SqlServerReviewWebFactory :
        WebApplicationFactory<CertificatesController>
    {
        private readonly string _connectionString;

        public SqlServerReviewWebFactory(string connectionString) =>
            _connectionString = connectionString;

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.ConfigureTestServices(services =>
            {
                // Тестът НИКОГА не използва LocalDB или реална база.
                services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
                services.AddDbContext<ApplicationDbContext>(
                    options => options.UseSqlServer(_connectionString));

                // Удостоверяването е подменено само в теста.
                // Controller, Authorization, EF Core и SQL са истински.
                services.AddAuthentication(options =>
                {
                    options.DefaultScheme = SqlTestAdminAuthHandler.Scheme;
                    options.DefaultAuthenticateScheme = SqlTestAdminAuthHandler.Scheme;
                    options.DefaultChallengeScheme = SqlTestAdminAuthHandler.Scheme;
                    options.DefaultForbidScheme = SqlTestAdminAuthHandler.Scheme;
                }).AddScheme<AuthenticationSchemeOptions, SqlTestAdminAuthHandler>(
                    SqlTestAdminAuthHandler.Scheme, _ => { });
            });
        }
    }

    private sealed class SqlTestAdminAuthHandler :
        AuthenticationHandler<AuthenticationSchemeOptions>
    {
        public const string Scheme = "SqlServerReviewTest";

        public SqlTestAdminAuthHandler(
            IOptionsMonitor<AuthenticationSchemeOptions> options,
            ILoggerFactory logger, UrlEncoder encoder)
            : base(options, logger, encoder) { }

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Test-User", out var ids))
                return Task.FromResult(AuthenticateResult.NoResult());

            var id = ids.ToString();
            if (id != "review-admin-a" && id != "review-admin-b")
                return Task.FromResult(AuthenticateResult.Fail("Unknown test user."));

            var identity = new ClaimsIdentity(
                new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, id),
                    new Claim(ClaimTypes.Name, id),
                    new Claim(ClaimTypes.Role, "Admin")
                }, Scheme);

            var ticket = new AuthenticationTicket(
                new ClaimsPrincipal(identity), Scheme);
            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }
}
