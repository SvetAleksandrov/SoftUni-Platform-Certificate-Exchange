namespace SoftUni_Platform_Certificate_Exchange.Tests;

using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SoftUni_Platform_Certificate_Exchange.Data;
using Xunit;

// Проверка на HTTP обработката на стари RowVersion стойности.
// SQLite е тестовият provider; SQL Server проверките са в отделния пакет.
public sealed class OptimisticConcurrencyTests
{
    [Fact]
    public async Task OrganizationEdit_OldVersion_Returns409WithoutOverwrite()
    {
        using var factory = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(factory, "admin");

        // Отваряме Edit преди конкурентната промяна.
        var token = await PortalTestHttp.Token(admin, "/Organizations/Edit/1");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var organization = await db.Organizations.SingleAsync(o => o.Id == 1);
            organization.Name = "Edited by another admin";
            organization.RowVersion = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
            await db.SaveChangesAsync();
        }

        // Изпращаме RowVersion от първоначалната форма.
        using var response = await PortalTestHttp.Post(
            admin, "/Organizations/Edit/1", token,
            ("Id", "1"), ("Name", "Stale edit"),
            ("IsActive", "true"));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        using var read = factory.Services.CreateScope();
        var verify = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal("Edited by another admin",
            (await verify.Organizations.AsNoTracking()
                .SingleAsync(o => o.Id == 1)).Name);
    }

    [Fact]
    public async Task CertificateEdit_OldVersion_Returns409WithoutOverwrite()
    {
        using var factory = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(factory, "client-a");

        var token = await PortalTestHttp.Token(client, "/Certificates/Edit/101");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var certificate = await db.CertificateSubmissions
                .SingleAsync(c => c.Id == 101);
            certificate.Description = "New description from another user";
            certificate.RowVersion = new byte[] { 8, 7, 6, 5, 4, 3, 2, 1 };
            await db.SaveChangesAsync();
        }

        using var response = await PortalTestHttp.Post(
            client, "/Certificates/Edit/101", token,
            ("Id", "101"), ("Description", "Outdated description"));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        using var read = factory.Services.CreateScope();
        var verify = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal("New description from another user",
            (await verify.CertificateSubmissions.AsNoTracking()
                .SingleAsync(c => c.Id == 101)).Description);
    }

    [Theory]
    [InlineData("/Organizations/Edit/1", "1")]
    [InlineData("/Certificates/Edit/101", "101")]
    public async Task Edit_MissingRowVersion_Returns400(
        string path, string id)
    {
        using var factory = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(factory, "admin");
        var token = await PortalTestHttp.Token(admin, path);

        using var response = await PortalTestHttp.Post(
            admin, path, token,
            ("Id", id),
            ("RowVersion", ""), // Преднамерено невалидна стойност
            ("Name", "Changed Organization"),
            ("Description", "Changed Certificate"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
