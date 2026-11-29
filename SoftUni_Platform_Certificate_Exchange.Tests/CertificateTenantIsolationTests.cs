namespace SoftUni_Platform_Certificate_Exchange.Tests;

using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SoftUni_Platform_Certificate_Exchange.Controllers;
using SoftUni_Platform_Certificate_Exchange.Data;
using SoftUni_Platform_Certificate_Exchange.Models;
using Xunit;

// Проверяваме реалните HTTP маршрути, без истински акаунти и SQL Server.
public sealed class CertificateTenantIsolationTests
    : IClassFixture<TenantIsolationWebFactory>
{
    private readonly TenantIsolationWebFactory _factory;

    public CertificateTenantIsolationTests(TenantIsolationWebFactory factory)
    {
        _factory = factory;
    }

    private HttpClient CreateClient(string? userId)
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });

        if (userId != null)
            client.DefaultRequestHeaders.Add("X-Test-User", userId);

        return client;
    }

    // Чужд сертификат трябва да изглежда несъществуващ.
    [Theory]
    [InlineData("Details")]
    [InlineData("Download")]
    [InlineData("Edit")]
    [InlineData("Delete")]
    public async Task ClientA_CannotOpen_ClientBCertificate(string action)
    {
        using var client = CreateClient("client-a");

        var response = await client.GetAsync($"/Certificates/{action}/202");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // Изолацията трябва да работи и в обратната посока.
    [Fact]
    public async Task ClientB_CannotOpen_ClientACertificate()
    {
        using var client = CreateClient("client-b");

        var response = await client.GetAsync("/Certificates/Details/101");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // Административният Review не е достъпен за Client.
    [Fact]
    public async Task Client_CannotAccessReview()
    {
        using var client = CreateClient("client-a");

        var response = await client.GetAsync("/Certificates/Review/101");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    // Клиентският списък показва само собствените записи.
    [Fact]
    public async Task ClientA_Index_ContainsOnlyOwnCertificate()
    {
        using var client = CreateClient("client-a");

        var response = await client.GetAsync("/Certificates");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("api.alpha.test", html);
        Assert.DoesNotContain("api.beta.test", html);
    }

    // Search не трябва да заобикаля ограничението по организация.
    [Fact]
    public async Task ClientA_Search_CannotFindClientBCertificate()
    {
        using var client = CreateClient("client-a");

        var response = await client.GetAsync(
            "/Certificates?hostnameSearch=api.beta.test");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(
            "No certificates match the selected filters.", html);
    }

    // Клиентът трябва да може да отвори собствения сертификат.
    [Fact]
    public async Task ClientA_CanOpenOwnCertificate()
    {
        using var client = CreateClient("client-a");

        var response = await client.GetAsync("/Certificates/Details/101");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("api.alpha.test", html);
    }

    // Admin има видимост върху всички организации.
    [Fact]
    public async Task Admin_Index_ContainsBothOrganizations()
    {
        using var client = CreateClient("admin");

        var response = await client.GetAsync("/Certificates");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("api.alpha.test", html);
        Assert.Contains("api.beta.test", html);
    }

    // Клиент от неактивна организация няма достъп.
    [Fact]
    public async Task InactiveOrganizationClient_IsForbidden()
    {
        using var client = CreateClient("client-inactive");

        var response = await client.GetAsync("/Certificates");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    // Потребител без Login не може да отвори Certificates.
    [Fact]
    public async Task AnonymousUser_CannotAccessCertificates()
    {
        using var client = CreateClient(null);

        var response = await client.GetAsync("/Certificates");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}

// Отделен тестов уеб сървър и SQLite база само в паметта.
public sealed class TenantIsolationWebFactory
    : WebApplicationFactory<CertificatesController>
{
    private readonly SqliteConnection _connection =
        new("Data Source=:memory:");

    public TenantIsolationWebFactory()
    {
        _connection.Open();

        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        db.Database.EnsureCreated();

        db.Organizations.AddRange(
            new Organization { Id = 1, Name = "Alpha Ltd", IsActive = true },
            new Organization { Id = 2, Name = "Beta Ltd", IsActive = true },
            new Organization { Id = 3, Name = "Inactive Ltd", IsActive = false });

        // Реални Identity роли, за да проверяваме и UserManager.
        var adminRole = new IdentityRole("Admin")
        {
            NormalizedName = "ADMIN"
        };
        var clientRole = new IdentityRole("Client")
        {
            NormalizedName = "CLIENT"
        };
        db.Roles.AddRange(adminRole, clientRole);

        db.Users.AddRange(
            TestUser("client-a", 1),
            TestUser("client-b", 2),
            TestUser("client-inactive", 3),
            TestUser("client-free", 1),
            TestUser("client-no-org", null),
            TestUser("client-change", 1, mustChangePassword: true),
            TestUser("unassigned", null),
            TestUser("admin", null));

        // Ролевите записи са необходими на UserManager.IsInRoleAsync.
        foreach (var id in new[]
        {
            "client-a", "client-b", "client-inactive",
            "client-free", "client-no-org", "client-change"
        })
        {
            db.UserRoles.Add(new IdentityUserRole<string>
            {
                UserId = id,
                RoleId = clientRole.Id
            });
        }
        db.UserRoles.Add(new IdentityUserRole<string>
        {
            UserId = "admin",
            RoleId = adminRole.Id
        });

        db.CertificateSubmissions.AddRange(
            new CertificateSubmission
            {
                Id = 101,
                OrganizationId = 1,
                UploadedByUserId = "client-a",
                TargetHostname = "api.alpha.test",
                Status = CertificateStatus.Submitted
            },
            new CertificateSubmission
            {
                Id = 202,
                OrganizationId = 2,
                UploadedByUserId = "client-b",
                TargetHostname = "api.beta.test",
                Status = CertificateStatus.Submitted
            });

        db.SaveChanges();
    }

    private static ApplicationUser TestUser(
        string id, int? organizationId, bool mustChangePassword = false)
    {
        var user = new ApplicationUser
        {
            Id = id,
            UserName = id,
            NormalizedUserName = id.ToUpperInvariant(),
            Email = $"{id}@example.test",
            NormalizedEmail = $"{id}@example.test".ToUpperInvariant(),
            EmailConfirmed = true,
            OrganizationId = organizationId,
            MustChangePassword = mustChangePassword,
            SecurityStamp = Guid.NewGuid().ToString("N")
        };

        // Позволява да тестваме реалната проверка на пароли.
        user.PasswordHash = new PasswordHasher<ApplicationUser>()
            .HashPassword(user, "StrongPassword123!");
        return user;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Без Development seed; реалният сайт не се стартира.
        builder.UseEnvironment("Production");

        builder.ConfigureTestServices(services =>
        {
            // Заменяме SQL Server с временна SQLite база.
            // В EF Core 8 това е достатъчно, за да заменим SQL Server.
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();

            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseSqlite(_connection));

            // Подменяме само удостоверяването за тестовия сървър.
            services.AddAuthentication(options =>
            {
                options.DefaultScheme = TenantTestAuthenticationHandler.TestSchemeName;
                options.DefaultAuthenticateScheme =
                    TenantTestAuthenticationHandler.TestSchemeName;
                options.DefaultChallengeScheme =
                    TenantTestAuthenticationHandler.TestSchemeName;
                options.DefaultForbidScheme =
                    TenantTestAuthenticationHandler.TestSchemeName;
            })
            .AddScheme<AuthenticationSchemeOptions,
                TenantTestAuthenticationHandler>(
                    TenantTestAuthenticationHandler.TestSchemeName, _ => { });
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
            _connection.Dispose();
    }
}

// HTTP заглавка избира фиктивен Identity потребител за всеки тест.
public sealed class TenantTestAuthenticationHandler
    : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string TestSchemeName = "TenantIsolationTest";

    public TenantTestAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("X-Test-User", out var values))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var userId = values.ToString();
        var role = userId switch
        {
            "admin" => "Admin",
            "unassigned" => "Unassigned",
            _ => "Client"
        };

        var identity = new ClaimsIdentity(
            new[]
            {
                new Claim(ClaimTypes.NameIdentifier, userId),
                new Claim(ClaimTypes.Name, userId),
                new Claim(ClaimTypes.Role, role)
            },
            TestSchemeName);

        var ticket = new AuthenticationTicket(
            new ClaimsPrincipal(identity), TestSchemeName);

        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
