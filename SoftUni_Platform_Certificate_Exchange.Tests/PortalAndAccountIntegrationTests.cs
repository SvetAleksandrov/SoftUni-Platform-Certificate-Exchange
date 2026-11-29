namespace SoftUni_Platform_Certificate_Exchange.Tests;

using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SoftUni_Platform_Certificate_Exchange.Data;
using SoftUni_Platform_Certificate_Exchange.Models;
using Xunit;

public class PortalAndAccountIntegrationTests
{
    [Theory]
    [InlineData(null, HttpStatusCode.OK)]
    [InlineData("admin", HttpStatusCode.OK)]
    [InlineData("client-a", HttpStatusCode.OK)]
    [InlineData("client-b", HttpStatusCode.OK)]
    [InlineData("client-inactive", HttpStatusCode.Forbidden)]
    [InlineData("client-no-org", HttpStatusCode.Forbidden)]
    [InlineData("unassigned", HttpStatusCode.Forbidden)]
    public async Task HomeDashboard_ByRole(
        string? userId, HttpStatusCode status)
    {
        using var f = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(f, userId);
        Assert.Equal(status, (await client.GetAsync("/")).StatusCode);
    }

    [Fact]
    public async Task HomeDashboard_ClientCannotSeeOtherOrganization()
    {
        using var f = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(f, "client-a");
        var html = await PortalTestHttp.Html(client, "/");
        Assert.Contains("api.alpha.test", html);
        Assert.DoesNotContain("api.beta.test", html);
    }

    [Theory]
    [InlineData("/Account/Login")]
    [InlineData("/Home/Privacy")]
    public async Task PublicPages_AreAvailable(string path)
    {
        using var f = new TenantIsolationWebFactory();
        using var guest = PortalTestHttp.Client(f, null);
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync(path)).StatusCode);
    }

    [Theory]
    [InlineData("/Account/ChangePassword")]
    [InlineData("/Account/Logout")]
    public async Task AnonymousUser_CannotUseAccountActions(string path)
    {
        using var f = new TenantIsolationWebFactory();
        using var guest = PortalTestHttp.Client(f, null);
        var response = await guest.GetAsync(path);
        // Logout няма GET action; то се защитава чрез POST.
        Assert.Contains(response.StatusCode,
            new[] { HttpStatusCode.Unauthorized, HttpStatusCode.NotFound,
                    HttpStatusCode.MethodNotAllowed });
    }

    [Fact]
    public async Task Login_InvalidPassword_ShowsErrorNotSuccess()
    {
        using var f = new TenantIsolationWebFactory();
        using var guest = PortalTestHttp.Client(f, null);
        var token = await PortalTestHttp.Token(guest, "/Account/Login");
        var response = await PortalTestHttp.Post(guest, "/Account/Login", token,
            ("Email", "client-a@example.test"), ("Password", "WrongPassword!!"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Invalid email or password",
            await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Login_UnknownEmail_ShowsError()
    {
        using var f = new TenantIsolationWebFactory();
        using var guest = PortalTestHttp.Client(f, null);
        var token = await PortalTestHttp.Token(guest, "/Account/Login");
        var response = await PortalTestHttp.Post(guest, "/Account/Login", token,
            ("Email", "nobody@example.test"), ("Password", PortalTestHttp.Password));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Invalid email or password",
            await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Login_ValidCredentials_RedirectsAndSetsIdentityCookie()
    {
        using var f = new TenantIsolationWebFactory();
        using var guest = PortalTestHttp.Client(f, null);
        var token = await PortalTestHttp.Token(guest, "/Account/Login");
        var response = await PortalTestHttp.Post(guest, "/Account/Login", token,
            ("Email", "client-a@example.test"),
            ("Password", PortalTestHttp.Password));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("Set-Cookie", response.Headers.Select(x => x.Key));
    }

    [Fact]
    public async Task Login_TemporaryPassword_RedirectsToChangePassword()
    {
        using var f = new TenantIsolationWebFactory();
        using var guest = PortalTestHttp.Client(f, null);
        var token = await PortalTestHttp.Token(guest, "/Account/Login");
        var response = await PortalTestHttp.Post(guest, "/Account/Login", token,
            ("Email", "client-change@example.test"),
            ("Password", PortalTestHttp.Password));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("ChangePassword", response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task MustChangePassword_BlocksOtherPages()
    {
        using var f = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(f, "client-change");
        var response = await client.GetAsync("/Certificates");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("ChangePassword", response.Headers.Location?.ToString());
        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync("/Account/ChangePassword")).StatusCode);
    }

    [Fact]
    public async Task ChangePassword_UpdatesHashAndFlag()
    {
        using var f = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(f, "client-change");
        var token = await PortalTestHttp.Token(client, "/Account/ChangePassword");
        var response = await PortalTestHttp.Post(
            client, "/Account/ChangePassword", token,
            ("CurrentPassword", PortalTestHttp.Password),
            ("NewPassword", "AnotherStrongPassword456!"),
            ("ConfirmPassword", "AnotherStrongPassword456!"));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = f.Services.CreateScope();
        var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await um.FindByIdAsync("client-change");
        Assert.NotNull(user);
        Assert.False(user.MustChangePassword);
        Assert.True(await um.CheckPasswordAsync(user, "AnotherStrongPassword456!"));
        Assert.False(await um.CheckPasswordAsync(user, PortalTestHttp.Password));
        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync("/Certificates")).StatusCode);
    }

    [Fact]
    public async Task ChangePassword_WrongCurrentPassword_DoesNotUpdate()
    {
        using var f = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(f, "client-change");
        var token = await PortalTestHttp.Token(client, "/Account/ChangePassword");
        var response = await PortalTestHttp.Post(client, "/Account/ChangePassword",
            token, ("CurrentPassword", "WrongPassword123!"),
            ("NewPassword", "AnotherStrongPassword456!"),
            ("ConfirmPassword", "AnotherStrongPassword456!"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.True((await db.Users.SingleAsync(u => u.Id == "client-change"))
            .MustChangePassword);
    }

    [Fact]
    public async Task ChangePassword_NoCsrf_IsRejected()
    {
        using var f = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(f, "client-change");
        var response = await client.PostAsync("/Account/ChangePassword",
            new FormUrlEncodedContent(new Dictionary<string, string>
            { ["CurrentPassword"] = PortalTestHttp.Password }));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("/Error/Status?code=404", HttpStatusCode.NotFound)]
    [InlineData("/Error/Status?code=403", HttpStatusCode.Forbidden)]
    [InlineData("/Error/Status?code=500", HttpStatusCode.InternalServerError)]
    [InlineData("/Error/ServerError", HttpStatusCode.InternalServerError)]
    public async Task ErrorRoutes_ReturnAppropriateStatus(
        string url, HttpStatusCode status)
    {
        using var f = new TenantIsolationWebFactory();
        using var guest = PortalTestHttp.Client(f, null);
        Assert.Equal(status, (await guest.GetAsync(url)).StatusCode);
    }
}
