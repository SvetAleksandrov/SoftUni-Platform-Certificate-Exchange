namespace SoftUni_Platform_Certificate_Exchange.Tests;

using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SoftUni_Platform_Certificate_Exchange.Data;
using SoftUni_Platform_Certificate_Exchange.Models;
using Xunit;

public class PaginationAndReloadIntegrationTests
{
    // Добавяме повече от 10 записа, за да проверим истинската страница 2.
    [Fact]
    public async Task Organizations_PageTwo_ContainsRemainingItems()
    {
        using var f = new TenantIsolationWebFactory();
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            for (var i = 0; i < 10; i++)
            {
                db.Organizations.Add(new Organization
                {
                    Name = $"Extra Organization {i:D2}",
                    IsActive = true
                });
            }
            await db.SaveChangesAsync();
        }

        using var admin = PortalTestHttp.Client(f, "admin");
        var first = await PortalTestHttp.Html(admin,
            "/Organizations?sort=organization_asc&page=1");
        var second = await PortalTestHttp.Html(admin,
            "/Organizations?sort=organization_asc&page=2");

        Assert.Contains("Page 1 of 2", first);
        Assert.Contains("Page 2 of 2", second);
        Assert.Contains("Extra Organization 09", second);
    }

    [Fact]
    public async Task Certificates_PageTwoAndFilters_KeepTenantIsolation()
    {
        using var f = new TenantIsolationWebFactory();
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            for (var i = 0; i < 12; i++)
            {
                db.CertificateSubmissions.Add(new CertificateSubmission
                {
                    OrganizationId = 1,
                    UploadedByUserId = "client-a",
                    TargetHostname = $"extra{i:D2}.alpha.test",
                    Status = CertificateStatus.Submitted,
                    CreatedAtUtc = DateTime.UtcNow.AddMinutes(i)
                });
            }
            await db.SaveChangesAsync();
        }

        using var client = PortalTestHttp.Client(f, "client-a");
        var page2 = await PortalTestHttp.Html(client,
            "/Certificates?sort=submitted_desc&page=2");
        Assert.Contains("Page 2 of 2", page2);
        Assert.DoesNotContain("api.beta.test", page2);

        // Дори при търсене по чужд hostname не виждаме чужди данни.
        var filtered = await PortalTestHttp.Html(client,
            "/Certificates?hostnameSearch=api.beta.test&sort=hostname_asc");
        Assert.Contains("No certificates match the selected filters.", filtered);
    }

    [Fact]
    public async Task Users_PaginationAndSearch_WorkAcrossReload()
    {
        using var f = new TenantIsolationWebFactory();
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            for (var i = 0; i < 12; i++)
            {
                db.Users.Add(new ApplicationUser
                {
                    UserName = $"listuser{i:D2}",
                    NormalizedUserName = $"LISTUSER{i:D2}",
                    Email = $"listuser{i:D2}@example.test",
                    NormalizedEmail = $"LISTUSER{i:D2}@EXAMPLE.TEST",
                    FirstName = $"Name{i:D2}",
                    LastName = $"Surname{i:D2}",
                    OrganizationId = 1
                });
            }
            await db.SaveChangesAsync();
        }

        using var admin = PortalTestHttp.Client(f, "admin");
        var page2 = await PortalTestHttp.Html(admin, "/Users?sort=lastname_asc&page=2");
        Assert.Contains("Page 2 of 2", page2);

        var filter = await PortalTestHttp.Html(admin,
            "/Users?firstNameSearch=Name11&sort=firstname_desc&groupBy=organization");
        Assert.Contains("Name11", filter);
        Assert.DoesNotContain("Name10", filter);
    }

    [Theory]
    [InlineData("/Certificates?groupBy=status&sort=status_desc")]
    [InlineData("/Certificates?groupBy=organization&sort=organization_asc")]
    [InlineData("/Certificates?groupBy=hostname&sort=hostname_desc")]
    [InlineData("/Certificates?groupBy=validfrom&sort=validfrom_desc")]
    [InlineData("/Certificates?groupBy=validto&sort=validto_desc")]
    [InlineData("/Certificates?groupBy=submitted&sort=submitted_asc")]
    [InlineData("/Certificates?sort=bad&groupBy=bad&page=-10")]
    [InlineData("/Certificates?validFromDate=2026-01-01&validToDate=2027-01-01")]
    [InlineData("/Certificates?submittedDate=2026-11-29")]
    public async Task CertificateFilters_GroupingSortingAndDates_AreSafe(string url)
    {
        using var f = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(f, "admin");
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(url)).StatusCode);
    }
}
