namespace SecureCertPortal.E2E.Tests;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SoftUni_Platform_Certificate_Exchange.Controllers;
using SoftUni_Platform_Certificate_Exchange.Data;
using SoftUni_Platform_Certificate_Exchange.Models;

// Истинска Identity конфигурация + изолирана SQLite база.
// НЯМА тестов AuthenticationHandler, X-Test-User или production база.
public sealed class RealIdentityWebFactory
    : WebApplicationFactory<CertificatesController>
{
    public const string Password = "BrowserTestPass123!";
    public const string NewPassword = "BrowserChangedPass456!";
    public const string AdminEmail = "admin-e2e@example.test";
    public const string ClientEmail = "client-e2e@example.test";
    public const string FirstLoginEmail = "first-login-e2e@example.test";
    public const string OtherClientEmail = "other-client-e2e@example.test";

    private readonly bool _shortSession;
    private readonly SqliteConnection _database = new("Data Source=:memory:");

    public RealIdentityWebFactory(bool shortSession = false)
    {
        _shortSession = shortSession;
        _database.Open();

        // Стартираме реалните Identity услуги и създаваме данни само за теста.
        using var scope = Services.CreateScope();
        SeedAsync(scope.ServiceProvider).GetAwaiter().GetResult();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Без Development IdentitySeeder или локален SQL Server.
        builder.UseEnvironment("Production");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.AddDbContext<ApplicationDbContext>(
                options => options.UseSqlite(_database));

            // Кратка реална cookie lifetime само в сценария за изтичане.
            if (_shortSession)
            {
                services.ConfigureApplicationCookie(options =>
                {
                    options.ExpireTimeSpan = TimeSpan.FromSeconds(2);
                    options.SlidingExpiration = false;
                });
            }

            // Не подменяме authentication/authorization schemes.
        });
    }

    private static async Task SeedAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();

        await db.Database.EnsureCreatedAsync();

        foreach (var role in new[] { "Admin", "Client" })
            RequireSuccess(await roles.CreateAsync(new IdentityRole(role)));

        var alpha = new Organization
        {
            Name = "E2E Alpha Logistics", IsActive = true
        };
        var beta = new Organization
        {
            Name = "E2E Beta Systems", IsActive = true
        };
        db.Organizations.AddRange(alpha, beta);
        await db.SaveChangesAsync();

        var admin = await AddUserAsync(
            users, AdminEmail, "Admin", null, mustChange: false);
        var client = await AddUserAsync(
            users, ClientEmail, "Client", alpha.Id, mustChange: false);
        await AddUserAsync(
            users, FirstLoginEmail, "Client", alpha.Id, mustChange: true);
        var other = await AddUserAsync(
            users, OtherClientEmail, "Client", beta.Id, mustChange: false);

        db.CertificateSubmissions.AddRange(
            new CertificateSubmission
            {
                OrganizationId = alpha.Id,
                UploadedByUserId = client.Id,
                TargetHostname = "identity.alpha.test",
                Status = CertificateStatus.Submitted
            },
            new CertificateSubmission
            {
                OrganizationId = beta.Id,
                UploadedByUserId = other.Id,
                TargetHostname = "identity.beta.test",
                Status = CertificateStatus.Submitted
            });
        await db.SaveChangesAsync();
    }

    private static async Task<ApplicationUser> AddUserAsync(
        UserManager<ApplicationUser> manager, string email, string role,
        int? organizationId, bool mustChange)
    {
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FirstName = role == "Admin" ? "Portal" : "Client",
            LastName = "BrowserTest",
            OrganizationId = organizationId,
            MustChangePassword = mustChange
        };

        // UserManager генерира истински Identity password hash.
        RequireSuccess(await manager.CreateAsync(user, Password));
        RequireSuccess(await manager.AddToRoleAsync(user, role));
        return user;
    }

    private static void RequireSuccess(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join("; ",
                result.Errors.Select(e => e.Description)));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _database.Dispose();
    }
}
