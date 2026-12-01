namespace SoftUni_Platform_Certificate_Exchange.Tests;

using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SoftUni_Platform_Certificate_Exchange.Data;
using SoftUni_Platform_Certificate_Exchange.Models;
using Xunit;

// Проверяваме Audit записи, останали след изтриване на сертификата.
// Не разчитаме само на забранения бутон: изпращаме и директен HTTP POST.
public class AuditHistoryProtectionTests
{
    [Fact]
    public async Task Organization_WithOnlyAuditHistory_CannotBeDeleted()
    {
        using var factory = new TenantIsolationWebFactory();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            // Организацията няма нито потребители, нито сертификати.
            db.Organizations.Add(new Organization
            {
                Id = 99, Name = "Historical Organization", IsActive = true
            });
            db.CertificateAuditEvents.Add(new CertificateAuditEvent
            {
                OrganizationId = 99,
                CertificateSubmissionId = null,
                TargetHostname = "archived.example.test",
                PerformedByUserId = "admin",
                EventType = CertificateAuditEventType.Submitted
            });
            await db.SaveChangesAsync();
        }

        using var admin = PortalTestHttp.Client(factory, "admin");

        // GET страницата трябва да показва предупреждение и без Delete бутон.
        var html = await PortalTestHttp.Html(admin, "/Organizations/Delete/99");
        Assert.Contains("audit history", html);
        Assert.DoesNotContain("Delete Organization</button>", html);

        // Проверяваме сървърната защита при директно изпратен POST.
        var token = await PortalTestHttp.Token(admin, "/Organizations/Delete/99");
        using var response = await PortalTestHttp.Post(
            admin, "/Organizations/Delete/99", token);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var verifyScope = factory.Services.CreateScope();
        var verify = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.True(await verify.Organizations.AnyAsync(o => o.Id == 99));
        Assert.True(await verify.CertificateAuditEvents.AnyAsync(
            e => e.OrganizationId == 99 &&
                 e.TargetHostname == "archived.example.test"));
    }

    [Fact]
    public async Task User_WithOnlyAuditHistory_CannotBeDeleted()
    {
        using var factory = new TenantIsolationWebFactory();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.CertificateAuditEvents.Add(new CertificateAuditEvent
            {
                OrganizationId = 1,
                CertificateSubmissionId = null,
                TargetHostname = "historical.alpha.test",
                PerformedByUserId = "client-free",
                EventType = CertificateAuditEventType.Submitted
            });
            await db.SaveChangesAsync();
        }

        using var admin = PortalTestHttp.Client(factory, "admin");

        // Във формата не предлагаме изтриване на потребител с история.
        var html = await PortalTestHttp.Html(admin, "/Users/Delete/client-free");
        Assert.Contains("audit history", html);
        Assert.DoesNotContain("Delete User</button>", html);

        // Директен POST трябва също да бъде отказан.
        var token = await PortalTestHttp.Token(admin, "/Users/Delete/client-free");
        using var response = await PortalTestHttp.Post(
            admin, "/Users/Delete/client-free", token);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var verifyScope = factory.Services.CreateScope();
        var verify = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.True(await verify.Users.AnyAsync(u => u.Id == "client-free"));
        Assert.True(await verify.CertificateAuditEvents.AnyAsync(
            e => e.PerformedByUserId == "client-free" &&
                 e.TargetHostname == "historical.alpha.test"));
    }

    [Fact]
    public async Task User_WithOnlyAuditHistory_CannotChangeOrganization()
    {
        using var factory = new TenantIsolationWebFactory();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.CertificateAuditEvents.Add(new CertificateAuditEvent
            {
                OrganizationId = 1,
                CertificateSubmissionId = null,
                TargetHostname = "previous.alpha.test",
                PerformedByUserId = "client-free",
                EventType = CertificateAuditEventType.Submitted
            });
            await db.SaveChangesAsync();
        }

        using var admin = PortalTestHttp.Client(factory, "admin");
        var token = await PortalTestHttp.Token(admin, "/Users/Edit/client-free");

        // Опит за прехвърляне от Alpha (1) към Beta (2).
        using var response = await PortalTestHttp.Post(
            admin, "/Users/Edit/client-free", token,
            ("Id", "client-free"),
            ("FirstName", "Audit"),
            ("LastName", "User"),
            ("Email", "client-free@example.test"),
            ("OrganizationId", "2"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("audit history",
            await response.Content.ReadAsStringAsync());

        using var verifyScope = factory.Services.CreateScope();
        var verify = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var user = await verify.Users.AsNoTracking()
            .SingleAsync(u => u.Id == "client-free");
        Assert.Equal(1, user.OrganizationId);
        Assert.True(await verify.CertificateAuditEvents.AnyAsync(
            e => e.OrganizationId == 1 &&
                 e.PerformedByUserId == "client-free"));
    }
}
