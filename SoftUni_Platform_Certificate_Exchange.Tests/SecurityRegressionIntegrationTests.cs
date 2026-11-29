namespace SoftUni_Platform_Certificate_Exchange.Tests;

using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SoftUni_Platform_Certificate_Exchange.Data;
using SoftUni_Platform_Certificate_Exchange.Models;
using Xunit;

public class SecurityRegressionIntegrationTests
{
    [Theory]
    [InlineData("/Certificates")]
    [InlineData("/Certificates/Create")]
    [InlineData("/Certificates/Details/101")]
    [InlineData("/Certificates/Download/101")]
    [InlineData("/Certificates/Edit/101")]
    [InlineData("/Certificates/Delete/101")]
    public async Task UnknownRole_DoesNotGetCertificateAccess(string url)
    {
        using var f = new TenantIsolationWebFactory();
        using var stranger = PortalTestHttp.Client(f, "unassigned");
        Assert.Equal(HttpStatusCode.Forbidden,
            (await stranger.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task OrganizationDetails_ListsOnlyItsOwnUsers()
    {
        using var f = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(f, "admin");
        var html = await PortalTestHttp.Html(admin, "/Organizations/Details/1");
        Assert.Contains("client-a@example.test", html);
        Assert.DoesNotContain("client-b@example.test", html);
    }

    [Fact]
    public async Task CertificateIndex_UsesOwnOrganizationOnly()
    {
        using var f = new TenantIsolationWebFactory();
        using var a = PortalTestHttp.Client(f, "client-a");
        using var b = PortalTestHttp.Client(f, "client-b");

        Assert.Contains("api.alpha.test",
            await PortalTestHttp.Html(a, "/Certificates"));
        Assert.DoesNotContain("api.beta.test",
            await PortalTestHttp.Html(a, "/Certificates"));
        Assert.Contains("api.beta.test",
            await PortalTestHttp.Html(b, "/Certificates"));
        Assert.DoesNotContain("api.alpha.test",
            await PortalTestHttp.Html(b, "/Certificates"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("../../secret.pem")]
    [InlineData("garbage.cer")]
    [InlineData("00000000000000000000000000000000.pfx")]
    public async Task Download_InvalidStorageKey_IsRejected(string? storageKey)
    {
        using var f = new TenantIsolationWebFactory();
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var cert = await db.CertificateSubmissions.SingleAsync(c => c.Id == 101);
            cert.StorageKey = storageKey;
            await db.SaveChangesAsync();
        }

        using var client = PortalTestHttp.Client(f, "client-a");
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync("/Certificates/Download/101")).StatusCode);
    }

    [Fact]
    public async Task Download_ValidFormatButMissingFile_IsNotFound()
    {
        using var f = new TenantIsolationWebFactory();
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var cert = await db.CertificateSubmissions.SingleAsync(c => c.Id == 101);
            cert.StorageKey = "ffffffffffffffffffffffffffffffff.cer";
            await db.SaveChangesAsync();
        }
        using var admin = PortalTestHttp.Client(f, "admin");
        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.GetAsync("/Certificates/Download/101")).StatusCode);
    }

    [Fact]
    public async Task Edit_InvalidOverlongDescription_DoesNotPersist()
    {
        using var f = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(f, "client-a");
        var token = await PortalTestHttp.Token(client, "/Certificates/Edit/101");
        var response = await PortalTestHttp.Post(client,
            "/Certificates/Edit/101", token, ("Id", "101"),
            ("Description", new string('A', 501)));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Null((await db.CertificateSubmissions
            .SingleAsync(c => c.Id == 101)).Description);
    }

    [Fact]
    public async Task Edit_DescriptionIsTrimmed()
    {
        using var f = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(f, "client-a");
        var token = await PortalTestHttp.Token(client, "/Certificates/Edit/101");
        var response = await PortalTestHttp.Post(client,
            "/Certificates/Edit/101", token,
            ("Id", "101"), ("Description", "  Safe description  "));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal("Safe description",
            (await db.CertificateSubmissions.SingleAsync(c => c.Id == 101))
            .Description);
    }

    [Theory]
    [InlineData(CertificateStatus.Approved)]
    [InlineData(CertificateStatus.Rejected)]
    [InlineData(CertificateStatus.Draft)]
    public async Task Review_InvalidStatus_CannotOpenForm(
        CertificateStatus status)
    {
        using var f = new TenantIsolationWebFactory();
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var cert = await db.CertificateSubmissions.SingleAsync(c => c.Id == 101);
            cert.Status = status;
            await db.SaveChangesAsync();
        }
        using var admin = PortalTestHttp.Client(f, "admin");
        Assert.Equal(HttpStatusCode.BadRequest,
            (await admin.GetAsync("/Certificates/Review/101")).StatusCode);
    }

    [Fact]
    public async Task Review_FormAndRouteIdMismatch_IsBadRequest()
    {
        using var f = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(f, "admin");
        var token = await PortalTestHttp.Token(admin, "/Certificates/Review/101");
        var response = await PortalTestHttp.Post(admin,
            "/Certificates/Review/101", token,
            ("CertificateSubmissionId", "202"), ("Decision", "0"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UserEdit_DuplicateEmail_NotPersisted()
    {
        using var f = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(f, "admin");
        var token = await PortalTestHttp.Token(admin, "/Users/Edit/client-free");
        var response = await PortalTestHttp.Post(admin,
            "/Users/Edit/client-free", token,
            ("Id", "client-free"), ("FirstName", "Peter"),
            ("LastName", "Tester"), ("Email", "client-b@example.test"),
            ("OrganizationId", "1"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal("client-free@example.test",
            (await db.Users.SingleAsync(u => u.Id == "client-free")).Email);
    }

    [Fact]
    public async Task UserEdit_InactiveOrganization_NotPersisted()
    {
        using var f = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(f, "admin");
        var token = await PortalTestHttp.Token(admin, "/Users/Edit/client-free");
        var response = await PortalTestHttp.Post(admin,
            "/Users/Edit/client-free", token,
            ("Id", "client-free"), ("FirstName", "Peter"),
            ("LastName", "Tester"), ("Email", "client-free@example.test"),
            ("OrganizationId", "3"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(1, (await db.Users.SingleAsync(u => u.Id == "client-free"))
            .OrganizationId);
    }

    [Fact]
    public async Task UserEdit_EmailChange_RotatesSecurityStamp()
    {
        using var f = new TenantIsolationWebFactory();
        string? before;
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            before = (await db.Users.AsNoTracking()
                .SingleAsync(u => u.Id == "client-free")).SecurityStamp;
        }
        using var admin = PortalTestHttp.Client(f, "admin");
        var token = await PortalTestHttp.Token(admin, "/Users/Edit/client-free");
        var response = await PortalTestHttp.Post(admin,
            "/Users/Edit/client-free", token,
            ("Id", "client-free"), ("FirstName", "Peter"),
            ("LastName", "Tester"), ("Email", "changed.email@example.test"),
            ("OrganizationId", "1"));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        using var scope2 = f.Services.CreateScope();
        var db2 = scope2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var user = await db2.Users.AsNoTracking()
            .SingleAsync(u => u.Id == "client-free");
        Assert.NotEqual(before, user.SecurityStamp);
    }

    [Fact]
    public async Task UserDelete_AdminAccountPostIsForbidden()
    {
        using var f = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(f, "admin");
        var token = await PortalTestHttp.Token(admin, "/Users/Delete/client-free");
        var response = await PortalTestHttp.Post(admin,
            "/Users/Delete/admin", token);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.True(await db.Users.AnyAsync(u => u.Id == "admin"));
    }

    [Fact]
    public async Task OrganizationCreate_ClientPostIsForbidden()
    {
        using var f = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(f, "client-a");
        var token = await PortalTestHttp.Token(client, "/Certificates/Edit/101");
        var response = await PortalTestHttp.Post(client,
            "/Organizations/Create", token, ("Name", "Unsafe Entity"));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(3, await db.Organizations.CountAsync());
    }
}
