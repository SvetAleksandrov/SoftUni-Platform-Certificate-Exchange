namespace SecureCertPortal.SqlServer.Tests;

using Microsoft.EntityFrameworkCore;
using SoftUni_Platform_Certificate_Exchange.Data;
using SoftUni_Platform_Certificate_Exchange.Models;
using Testcontainers.MsSql;
using Xunit;

// Истински SQL Server контейнер: никаква връзка към production.
// Всеки тест използва нов контейнер и миграциите на приложението.
public sealed class RealSqlServerTests
{
    private static ApplicationDbContext Context(string connectionString)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        return new ApplicationDbContext(options);
    }

    private static async Task<MsSqlContainer> SqlServerAsync()
    {
        // Docker Desktop трябва да работи локално.
        var container = new MsSqlBuilder(
            "mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04")
            .Build();
        await container.StartAsync();
        return container;
    }

    [Fact]
    public async Task FreshDatabase_AllMigrationsAndTablesAreCreated()
    {
        await using var container = await SqlServerAsync();
        await using var db = Context(container.GetConnectionString());

        // Тества истинските EF Core миграции, НЕ EnsureCreated().
        await db.Database.MigrateAsync();
        var pending = await db.Database.GetPendingMigrationsAsync();
        Assert.Empty(pending);

        // Основните бизнес таблици съществуват и приемат записи.
        db.Organizations.Add(new Organization
        {
            Name = "Migration Smoke Test", IsActive = true
        });
        await db.SaveChangesAsync();
        Assert.Equal(1, await db.Organizations.CountAsync());
    }

    [Fact]
    public async Task OrganizationWithCertificate_CannotBeDeleted()
    {
        await using var container = await SqlServerAsync();
        var cs = container.GetConnectionString();

        int orgId;
        await using (var seed = Context(cs))
        {
            await seed.Database.MigrateAsync();
            var organization = new Organization
            { Name = "Blocked Organization", IsActive = true };
            seed.Organizations.Add(organization);
            await seed.SaveChangesAsync();
            orgId = organization.Id;

            seed.CertificateSubmissions.Add(new CertificateSubmission
            {
                OrganizationId = orgId,
                UploadedByUserId = "test-user",
                TargetHostname = "blocked.example.test",
                Status = CertificateStatus.Submitted
            });
            await seed.SaveChangesAsync();
        }

        // Различен DbContext, за да нямаме локален Change Tracking ефект.
        await using (var remove = Context(cs))
        {
            var org = await remove.Organizations.SingleAsync(o => o.Id == orgId);
            remove.Organizations.Remove(org);
            await Assert.ThrowsAsync<DbUpdateException>(
                () => remove.SaveChangesAsync());
        }

        await using var verify = Context(cs);
        Assert.True(await verify.Organizations.AnyAsync(o => o.Id == orgId));
        Assert.Equal(1, await verify.CertificateSubmissions
            .CountAsync(c => c.OrganizationId == orgId));
    }

    [Fact]
    public async Task UniqueReviewConstraint_DoesNotAllowSecondDecision()
    {
        await using var container = await SqlServerAsync();
        var cs = container.GetConnectionString();
        int certificateId;
        await using (var seed = Context(cs))
        {
            await seed.Database.MigrateAsync();
            var org = new Organization { Name = "Review Org" };
            seed.Organizations.Add(org);
            await seed.SaveChangesAsync();
            var certificate = new CertificateSubmission
            {
                OrganizationId = org.Id,
                UploadedByUserId = "client",
                TargetHostname = "review.example.test",
                Status = CertificateStatus.Submitted
            };
            seed.CertificateSubmissions.Add(certificate);
            await seed.SaveChangesAsync();
            certificateId = certificate.Id;
        }

        await using var first = Context(cs);
        await using var second = Context(cs);
        first.CertificateReviews.Add(new CertificateReview
        {
            CertificateSubmissionId = certificateId,
            ReviewedByUserId = "admin-a",
            Decision = CertificateReviewDecision.Approved
        });
        second.CertificateReviews.Add(new CertificateReview
        {
            CertificateSubmissionId = certificateId,
            ReviewedByUserId = "admin-b",
            Decision = CertificateReviewDecision.Rejected,
            Comment = "Different decision"
        });

        // Два отделни контекста се опитват да запишат различно решение.
        // SQL Server unique index трябва да допусне само един запис.
        var attempts = await Task.WhenAll(
            SaveResultAsync(first), SaveResultAsync(second));
        Assert.Equal(1, attempts.Count(x => x));

        await using var verify = Context(cs);
        Assert.Equal(1, await verify.CertificateReviews
            .CountAsync(r => r.CertificateSubmissionId == certificateId));
    }

    [Fact]
    public async Task AuditHistory_RemainsWhenCertificateIsDeleted()
    {
        await using var container = await SqlServerAsync();
        var cs = container.GetConnectionString();
        int certId;

        await using (var seed = Context(cs))
        {
            await seed.Database.MigrateAsync();
            var org = new Organization { Name = "Audit Org" };
            seed.Organizations.Add(org);
            await seed.SaveChangesAsync();

            var certificate = new CertificateSubmission
            {
                OrganizationId = org.Id,
                UploadedByUserId = "client",
                TargetHostname = "audit.example.test",
                Status = CertificateStatus.Submitted
            };
            seed.CertificateSubmissions.Add(certificate);
            seed.CertificateAuditEvents.Add(new CertificateAuditEvent
            {
                CertificateSubmission = certificate,
                OrganizationId = org.Id,
                TargetHostname = "audit.example.test",
                PerformedByUserId = "client",
                EventType = CertificateAuditEventType.Submitted
            });
            await seed.SaveChangesAsync();
            certId = certificate.Id;
        }

        await using (var delete = Context(cs))
        {
            var certificate = await delete.CertificateSubmissions
                .SingleAsync(c => c.Id == certId);
            delete.CertificateSubmissions.Remove(certificate);
            await delete.SaveChangesAsync();
        }

        await using var verify = Context(cs);
        Assert.False(await verify.CertificateSubmissions
            .AnyAsync(c => c.Id == certId));
        var audit = await verify.CertificateAuditEvents.SingleAsync();
        Assert.Null(audit.CertificateSubmissionId);
        Assert.Equal("audit.example.test", audit.TargetHostname);
    }

    [Fact]
    public async Task FailedTransaction_RollsBackAllChanges()
    {
        await using var container = await SqlServerAsync();
        var cs = container.GetConnectionString();

        await using (var db = Context(cs))
        {
            await db.Database.MigrateAsync();
            await using var transaction = await db.Database.BeginTransactionAsync();

            db.Organizations.Add(new Organization { Name = "Rollback Org" });
            await db.SaveChangesAsync();
            // Симулираме грешка след първия запис.
            await transaction.RollbackAsync();
        }

        await using var verify = Context(cs);
        Assert.False(await verify.Organizations.AnyAsync(
            o => o.Name == "Rollback Org"));
    }

    private static async Task<bool> SaveResultAsync(ApplicationDbContext db)
    {
        try
        {
            await db.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }
}
