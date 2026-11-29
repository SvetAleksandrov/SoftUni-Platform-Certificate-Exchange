namespace SoftUni_Platform_Certificate_Exchange.Tests;

using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SoftUni_Platform_Certificate_Exchange.Data;
using Xunit;

public class OrganizationManagementIntegrationTests
{
    // За всеки тест нова временна база; няма зависимост между тестовете.
    [Theory]
    [InlineData("/Organizations")]
    [InlineData("/Organizations/Create")]
    [InlineData("/Organizations/Edit/1")]
    [InlineData("/Organizations/Delete/1")]
    [InlineData("/Organizations/Details/1")]
    [InlineData("/Admin/Overview")]
    public async Task AdminRoutes_RejectClientAndAnonymous(string path)
    {
        using var f = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(f, "client-a");
        using var guest = PortalTestHttp.Client(f, null);

        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await guest.GetAsync(path)).StatusCode);
    }

    [Theory]
    [InlineData("/Organizations")]
    [InlineData("/Organizations/Create")]
    [InlineData("/Organizations/Edit/1")]
    [InlineData("/Organizations/Delete/1")]
    [InlineData("/Organizations/Details/1")]
    [InlineData("/Admin/Overview")]
    public async Task Admin_CanOpenManagementPages(string path)
    {
        using var f = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(f, "admin");

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(path)).StatusCode);
    }

    [Theory]
    [InlineData("?statusSearch=active&sort=organization_desc&groupBy=status")]
    [InlineData("?statusSearch=inactive&sort=status_asc&groupBy=registration")]
    [InlineData("?organizationSearch=Alpha&registrationSearch=")]
    [InlineData("?sort=unsupported&groupBy=unsupported&page=-5")]
    [InlineData("?page=999")]
    public async Task Index_AllowsFiltersSortingAndPaging(string query)
    {
        using var f = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(f, "admin");

        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync("/Organizations" + query)).StatusCode);
    }

    [Fact]
    public async Task Create_TrimAndReload_Persists()
    {
        using var f = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(f, "admin");
        var token = await PortalTestHttp.Token(client, "/Organizations/Create");

        var response = await PortalTestHttp.Post(client, "/Organizations/Create",
            token, ("Name", "   Gamma Ltd   "), ("RegistrationNumber", "  BG777  "));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var newOrg = await db.Organizations.SingleAsync(o => o.Name == "Gamma Ltd");
        Assert.Equal("BG777", newOrg.RegistrationNumber);
        Assert.True(newOrg.IsActive);

        // Презареждаме страницата през HTTP, не четем само tracked entity.
        Assert.Contains("Gamma Ltd", await PortalTestHttp.Html(client, "/Organizations"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("AB")]
    public async Task Create_InvalidName_DoesNotSave(string name)
    {
        using var f = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(f, "admin");
        var token = await PortalTestHttp.Token(client, "/Organizations/Create");
        var response = await PortalTestHttp.Post(client, "/Organizations/Create", token,
            ("Name", name), ("RegistrationNumber", "BG100"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(3, await db.Organizations.CountAsync());
    }

    [Fact]
    public async Task Edit_ChangeAndReload_Persists()
    {
        using var f = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(f, "admin");
        var token = await PortalTestHttp.Token(client, "/Organizations/Edit/1");
        var response = await PortalTestHttp.Post(client, "/Organizations/Edit/1", token,
            ("Id", "1"), ("Name", "  Alpha Renamed  "),
            ("RegistrationNumber", "BG001"), ("IsActive", "false"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var org = await db.Organizations.AsNoTracking().SingleAsync(o => o.Id == 1);
        Assert.Equal("Alpha Renamed", org.Name);
        Assert.False(org.IsActive);
        Assert.Contains("Alpha Renamed",
            await PortalTestHttp.Html(client, "/Organizations/Details/1"));
    }

    [Fact]
    public async Task Edit_MismatchedIds_Returns400()
    {
        using var f = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(f, "admin");
        var token = await PortalTestHttp.Token(client, "/Organizations/Edit/1");
        var response = await PortalTestHttp.Post(client, "/Organizations/Edit/1", token,
            ("Id", "2"), ("Name", "Malicious Rename"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Delete_WithRelatedUsersOrCertificates_KeepsOrganization()
    {
        using var f = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(f, "admin");
        var token = await PortalTestHttp.Token(client, "/Organizations/Delete/1");
        var response = await PortalTestHttp.Post(
            client, "/Organizations/Delete/1", token);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.True(await db.Organizations.AnyAsync(o => o.Id == 1));
    }

    [Fact]
    public async Task Delete_EmptyOrganization_RemovesIt()
    {
        using var f = new TenantIsolationWebFactory();
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Organizations.Add(new SoftUni_Platform_Certificate_Exchange.Models.Organization
            { Id = 99, Name = "Temporary Organization", IsActive = true });
            await db.SaveChangesAsync();
        }

        using var client = PortalTestHttp.Client(f, "admin");
        var token = await PortalTestHttp.Token(client, "/Organizations/Delete/99");
        var response = await PortalTestHttp.Post(client, "/Organizations/Delete/99", token);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope2 = f.Services.CreateScope();
        var readDb = scope2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await readDb.Organizations.AnyAsync(o => o.Id == 99));
    }

    [Theory]
    [InlineData("/Organizations/Edit/999")]
    [InlineData("/Organizations/Delete/999")]
    [InlineData("/Organizations/Details/999")]
    public async Task MissingOrganization_Returns404(string path)
    {
        using var f = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(f, "admin");
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task Create_NoCsrf_DoesNotSave()
    {
        using var f = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(f, "admin");
        var response = await client.PostAsync("/Organizations/Create",
            new FormUrlEncodedContent(new Dictionary<string, string>
            { ["Name"] = "Unsafe Organization" }));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
