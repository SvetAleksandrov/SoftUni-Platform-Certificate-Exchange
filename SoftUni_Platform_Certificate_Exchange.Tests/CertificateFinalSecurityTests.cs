
namespace SoftUni_Platform_Certificate_Exchange.Tests;

using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SoftUni_Platform_Certificate_Exchange.Data;
using SoftUni_Platform_Certificate_Exchange.Models;
using Xunit;

public class CertificateFinalSecurityTests
{
    // Стартираме тестов HTTP клиент с избрана роля
    private static HttpClient CreateClient(
        TenantIsolationWebFactory factory,
        string? userId)
    {
        var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                BaseAddress = new Uri("https://localhost")
            });

        if (userId != null)
            client.DefaultRequestHeaders.Add(
                "X-Test-User", userId);

        return client;
    }

    // Взимаме реален CSRF token от позволена HTML форма
    private static async Task<string> GetToken(
        HttpClient client, string path)
    {
        var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var html = await response.Content.ReadAsStringAsync();

        var match = Regex.Match(
            html,
            @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");

        Assert.True(match.Success, "CSRF token not found.");

        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    // Изпращаме POST с валиден CSRF token
    private static Task<HttpResponseMessage> Post(
        HttpClient client,
        string path,
        string token,
        params (string Key, string Value)[] fields)
    {
        var data = new List<KeyValuePair<string, string>>
        {
            new("__RequestVerificationToken", token)
        };

        data.AddRange(fields.Select(x =>
            new KeyValuePair<string, string>(
                x.Key, x.Value)));

        return client.PostAsync(
            path,
            new FormUrlEncodedContent(data));
    }

    // Клиент A не може да редактира чужд сертификат
    [Fact]
    public async Task ClientA_CannotPostEdit_ForClientB()
    {
        using var factory = new TenantIsolationWebFactory();
        using var client = CreateClient(factory, "client-a");

        var token = await GetToken(
            client, "/Certificates/Edit/101");

        var response = await Post(
            client, "/Certificates/Edit/202", token,
            ("Id", "202"),
            ("Description", "Unauthorized change"));

        Assert.Equal(HttpStatusCode.NotFound,
            response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        // Проверяваме, че чуждите данни не са променени
        var certificate = await db.CertificateSubmissions
            .SingleAsync(c => c.Id == 202);

        Assert.Null(certificate.Description);
    }

    // Клиент A не може да изтрие чужд сертификат
    [Fact]
    public async Task ClientA_CannotPostDelete_ForClientB()
    {
        using var factory = new TenantIsolationWebFactory();
        using var client = CreateClient(factory, "client-a");

        var token = await GetToken(
            client, "/Certificates/Delete/101");

        var response = await Post(
            client, "/Certificates/Delete/202", token);

        Assert.Equal(HttpStatusCode.NotFound,
            response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        // Сертификатът на B трябва да продължи да съществува
        Assert.True(await db.CertificateSubmissions
            .AnyAsync(c => c.Id == 202));
    }

    // Клиент не може да изпрати Admin Review
    [Fact]
    public async Task Client_CannotPostReview()
    {
        using var factory = new TenantIsolationWebFactory();
        using var client = CreateClient(factory, "client-a");

        var token = await GetToken(
            client, "/Certificates/Edit/101");

        var response = await Post(
            client, "/Certificates/Review/101", token,
            ("CertificateSubmissionId", "101"),
            ("Decision", "0"));

        Assert.Equal(HttpStatusCode.Forbidden,
            response.StatusCode);
    }

    // Липсващ CSRF token трябва да блокира POST
    [Theory]
    [InlineData("Edit")]
    [InlineData("Delete")]
    [InlineData("Review")]
    public async Task Post_WithoutCsrfToken_Returns400(
        string action)
    {
        using var factory = new TenantIsolationWebFactory();
        using var client = CreateClient(factory, "admin");

        var data = new Dictionary<string, string>
        {
            ["Id"] = "101",
            ["CertificateSubmissionId"] = "101",
            ["Decision"] = "0"
        };

        var response = await client.PostAsync(
            $"/Certificates/{action}/101",
            new FormUrlEncodedContent(data));

        Assert.Equal(HttpStatusCode.BadRequest,
            response.StatusCode);
    }

    // Клиентът може да редактира само собствения сертификат
    [Fact]
    public async Task ClientA_CanEditOwnCertificate()
    {
        using var factory = new TenantIsolationWebFactory();
        using var client = CreateClient(factory, "client-a");

        var token = await GetToken(
            client, "/Certificates/Edit/101");

        var response = await Post(
            client, "/Certificates/Edit/101", token,
            ("Id", "101"),
            ("Description", "Updated by Client A"));

        Assert.Equal(HttpStatusCode.Redirect,
            response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        var own = await db.CertificateSubmissions
            .SingleAsync(c => c.Id == 101);

        var other = await db.CertificateSubmissions
            .SingleAsync(c => c.Id == 202);

        Assert.Equal("Updated by Client A", own.Description);
        Assert.Null(other.Description);
    }

    // Различно ID в URL и формата е невалидна заявка
    [Fact]
    public async Task Edit_MismatchedIds_Returns400()
    {
        using var factory = new TenantIsolationWebFactory();
        using var client = CreateClient(factory, "client-a");

        var token = await GetToken(
            client, "/Certificates/Edit/101");

        var response = await Post(
            client, "/Certificates/Edit/101", token,
            ("Id", "202"),
            ("Description", "Changed"));

        Assert.Equal(HttpStatusCode.BadRequest,
            response.StatusCode);
    }

    // Admin Review трябва да запише и статус, и история
    [Theory]
    [InlineData("0", CertificateStatus.Approved,
        CertificateAuditEventType.Approved, "Approved")]
    [InlineData("1", CertificateStatus.Rejected,
        CertificateAuditEventType.Rejected, "Rejected")]
    public async Task AdminReview_UpdatesAllRecords(
        string decision,
        CertificateStatus expectedStatus,
        CertificateAuditEventType expectedEvent,
        string comment)
    {
        using var factory = new TenantIsolationWebFactory();
        using var client = CreateClient(factory, "admin");

        var token = await GetToken(
            client, "/Certificates/Review/101");

        var response = await Post(
            client, "/Certificates/Review/101", token,
            ("CertificateSubmissionId", "101"),
            ("Decision", decision),
            ("Comment", comment));

        Assert.Equal(HttpStatusCode.Redirect,
            response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        var certificate = await db.CertificateSubmissions
            .SingleAsync(c => c.Id == 101);

        var review = await db.CertificateReviews
            .SingleAsync(r => r.CertificateSubmissionId == 101);

        var audit = await db.CertificateAuditEvents
            .SingleAsync(a => a.CertificateSubmissionId == 101);

        // Проверяваме действителното състояние на SQL данните
        Assert.Equal(expectedStatus, certificate.Status);
        Assert.Equal("admin", review.ReviewedByUserId);
        Assert.Equal(expectedEvent, audit.EventType);
        Assert.Equal("admin", audit.PerformedByUserId);
        Assert.Equal(1, audit.OrganizationId);
        Assert.Equal("api.alpha.test", audit.TargetHostname);
    }

    // Невалидно решение или отказ без коментар
    // не трябва да създава Review запис
    [Theory]
    [InlineData("1", "")]
    [InlineData("999", "Invalid decision")]
    public async Task InvalidReview_DoesNotSave(
        string decision, string comment)
    {
        using var factory = new TenantIsolationWebFactory();
        using var client = CreateClient(factory, "admin");

        var token = await GetToken(
            client, "/Certificates/Review/101");

        var response = await Post(
            client, "/Certificates/Review/101", token,
            ("CertificateSubmissionId", "101"),
            ("Decision", decision),
            ("Comment", comment));

        // Отново се показва формата с грешките
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        Assert.False(await db.CertificateReviews.AnyAsync());
        Assert.False(await db.CertificateAuditEvents.AnyAsync());

        var status = await db.CertificateSubmissions
            .Where(c => c.Id == 101)
            .Select(c => c.Status)
            .SingleAsync();

        Assert.Equal(CertificateStatus.Submitted, status);
    }

    // Не допускаме повторно решение за същия сертификат
    [Fact]
    public async Task Admin_CannotReviewTwice()
    {
        using var factory = new TenantIsolationWebFactory();
        using var client = CreateClient(factory, "admin");

        var token = await GetToken(
            client, "/Certificates/Review/101");

        var first = await Post(
            client, "/Certificates/Review/101", token,
            ("CertificateSubmissionId", "101"),
            ("Decision", "0"));

        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);

        var second = await Post(
            client, "/Certificates/Review/101", token,
            ("CertificateSubmissionId", "101"),
            ("Decision", "0"));

        Assert.Equal(HttpStatusCode.Conflict,
            second.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        Assert.Equal(1, await db.CertificateReviews.CountAsync());
        Assert.Equal(1, await db.CertificateAuditEvents.CountAsync());
    }
}
