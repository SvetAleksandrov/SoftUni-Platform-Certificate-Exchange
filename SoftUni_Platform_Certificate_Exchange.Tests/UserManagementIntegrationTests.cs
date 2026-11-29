namespace SoftUni_Platform_Certificate_Exchange.Tests;

using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SoftUni_Platform_Certificate_Exchange.Data;
using SoftUni_Platform_Certificate_Exchange.Models;
using Xunit;

public class UserManagementIntegrationTests
{
    [Theory]
    [InlineData("/Users")]
    [InlineData("/Users/Create")]
    [InlineData("/Users/Edit/client-a")]
    [InlineData("/Users/Delete/client-a")]
    public async Task ClientAndAnonymous_CannotUseUserManagement(string path)
    {
        using var f = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(f, "client-b");
        using var guest = PortalTestHttp.Client(f, null);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync(path)).StatusCode);
    }

    [Theory]
    [InlineData("/Users")]
    [InlineData("/Users/Create")]
    [InlineData("/Users/Edit/client-a")]
    [InlineData("/Users/Delete/client-a")]
    public async Task Admin_CanLoadUserForms(string path)
    {
        using var f = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(f, "admin");
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(path)).StatusCode);
    }

    [Theory]
    [InlineData("?emailSearch=client-a")]
    [InlineData("?firstNameSearch=NoSuchName")]
    [InlineData("?organizationSearch=Alpha&sort=organization_desc")]
    [InlineData("?organizationSearch=Internal&groupBy=organization")]
    [InlineData("?sort=invalid&groupBy=invalid&page=-5")]
    [InlineData("?page=999")]
    [InlineData("?departmentSearch=Sales&jobTitleSearch=CEO")]
    public async Task Index_FiltersAndPaging_AreSafe(string suffix)
    {
        using var f = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(f, "admin");
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/Users" + suffix)).StatusCode);
    }

    [Fact]
    public async Task Create_PersistsUserWithClientRoleAndTemporaryPasswordFlag()
    {
        using var f = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(f, "admin");
        var token = await PortalTestHttp.Token(admin, "/Users/Create");

        var response = await PortalTestHttp.Post(admin, "/Users/Create", token,
            ("OrganizationId", "1"), ("FirstName", "  Peter  "),
            ("LastName", "  Tester "), ("Email", "peter.tester@example.test"),
            ("PhoneNumber", "+359888123456"), ("Department", "Operations"),
            ("JobTitle", "Manager"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("peter.tester@example.test",
            await response.Content.ReadAsStringAsync());

        using var scope = f.Services.CreateScope();
        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();
        var created = await userManager.FindByEmailAsync("peter.tester@example.test");
        Assert.NotNull(created);
        Assert.Equal("Peter", created.FirstName);
        Assert.Equal("Tester", created.LastName);
        Assert.Equal(1, created.OrganizationId);
        Assert.True(created.MustChangePassword);
        Assert.True(await userManager.IsInRoleAsync(created, "Client"));

        // Reload: новият потребител присъства в списъка.
        Assert.Contains("peter.tester@example.test",
            await PortalTestHttp.Html(admin, "/Users?emailSearch=peter.tester"));
    }

    [Theory]
    [InlineData("3", "new.user1@example.test")]
    [InlineData("999", "new.user2@example.test")]
    [InlineData("1", "client-a@example.test")]
    public async Task Create_InvalidOrDuplicate_DoesNotSave(
        string organizationId, string email)
    {
        using var f = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(f, "admin");
        var token = await PortalTestHttp.Token(admin, "/Users/Create");
        var response = await PortalTestHttp.Post(admin, "/Users/Create", token,
            ("OrganizationId", organizationId), ("FirstName", "Peter"),
            ("LastName", "Tester"), ("Email", email));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(8, await db.Users.CountAsync());
    }

    [Fact]
    public async Task Edit_ClientUser_ChangesDetailsAndCanReload()
    {
        using var f = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(f, "admin");
        var token = await PortalTestHttp.Token(admin, "/Users/Edit/client-free");
        var response = await PortalTestHttp.Post(
            admin, "/Users/Edit/client-free", token,
            ("Id", "client-free"), ("FirstName", "Maria"),
            ("LastName", "Ivanova"), ("Email", "maria.ivanova@example.test"),
            ("OrganizationId", "2"), ("Department", "Finance"),
            ("JobTitle", "Analyst"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var user = await db.Users.AsNoTracking()
            .SingleAsync(u => u.Id == "client-free");
        Assert.Equal(2, user.OrganizationId);
        Assert.Equal("Maria", user.FirstName);
        Assert.Equal("Finance", user.Department);
        Assert.Equal("maria.ivanova@example.test", user.Email);
        Assert.Contains("Maria", await PortalTestHttp.Html(admin, "/Users/Edit/client-free"));
    }

    [Fact]
    public async Task Edit_WithCertificateHistory_CannotChangeOrganization()
    {
        using var f = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(f, "admin");
        var token = await PortalTestHttp.Token(admin, "/Users/Edit/client-a");
        var response = await PortalTestHttp.Post(
            admin, "/Users/Edit/client-a", token,
            ("Id", "client-a"), ("FirstName", "Peter"), ("LastName", "Ivanov"),
            ("Email", "client-a@example.test"), ("OrganizationId", "2"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(1, (await db.Users.AsNoTracking()
            .SingleAsync(u => u.Id == "client-a")).OrganizationId);
    }

    [Fact]
    public async Task Edit_MismatchedId_Returns400()
    {
        using var f = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(f, "admin");
        var token = await PortalTestHttp.Token(admin, "/Users/Edit/client-free");
        var response = await PortalTestHttp.Post(
            admin, "/Users/Edit/client-free", token,
            ("Id", "client-b"), ("FirstName", "Peter"),
            ("LastName", "Tester"), ("Email", "peter@example.test"),
            ("OrganizationId", "1"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Delete_WithCertificateHistory_DoesNotRemoveUser()
    {
        using var f = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(f, "admin");
        var token = await PortalTestHttp.Token(admin, "/Users/Delete/client-a");
        var response = await PortalTestHttp.Post(
            admin, "/Users/Delete/client-a", token);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.True(await db.Users.AnyAsync(u => u.Id == "client-a"));
    }

    [Fact]
    public async Task Delete_WithoutHistory_RemovesClient()
    {
        using var f = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(f, "admin");
        var token = await PortalTestHttp.Token(admin, "/Users/Delete/client-free");
        var response = await PortalTestHttp.Post(
            admin, "/Users/Delete/client-free", token);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.Users.AnyAsync(u => u.Id == "client-free"));
    }

    [Theory]
    [InlineData("/Users/Edit/admin")]
    [InlineData("/Users/Delete/admin")]
    public async Task AdminAccount_CannotBeEditedOrDeleted(string path)
    {
        using var f = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(f, "admin");
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync(path)).StatusCode);
    }

    [Theory]
    [InlineData("/Users/Edit/unknown")]
    [InlineData("/Users/Delete/unknown")]
    public async Task UnknownUser_Returns404(string path)
    {
        using var f = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(f, "admin");
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task Client_CannotPostUserCreation_EvenWithCsrf()
    {
        using var f = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(f, "admin");
        using var client = PortalTestHttp.Client(f, "client-a");
        // CSRF сесията е идентична за тестовия хост, но ролята се проверява отделно.
        var token = await PortalTestHttp.Token(client, "/Certificates/Edit/101");
        var response = await PortalTestHttp.Post(client, "/Users/Create", token,
            ("OrganizationId", "1"), ("FirstName", "Peter"),
            ("LastName", "Tester"), ("Email", "blocked@example.test"));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Create_NoCsrf_Returns400()
    {
        using var f = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(f, "admin");
        var response = await admin.PostAsync("/Users/Create",
            new FormUrlEncodedContent(new Dictionary<string, string>
            { ["Email"] = "bad@example.test" }));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
