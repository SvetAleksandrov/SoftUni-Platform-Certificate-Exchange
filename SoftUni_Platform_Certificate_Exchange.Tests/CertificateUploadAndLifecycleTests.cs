namespace SoftUni_Platform_Certificate_Exchange.Tests;

using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SoftUni_Platform_Certificate_Exchange.Data;
using SoftUni_Platform_Certificate_Exchange.Models;
using Xunit;

public class CertificateUploadAndLifecycleTests
{
    // Генерираме реален публичен TLS сертификат само за теста.
    private static byte[] CertificateFor(string hostname)
    {
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest(
            "CN=" + hostname, rsa, HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName(hostname);
        req.CertificateExtensions.Add(san.Build());

        using var certificate = req.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddDays(10));

        // Експортираме само публичната част, без private key.
        return certificate.Export(X509ContentType.Cert);
    }

    private static async Task<HttpResponseMessage> Upload(
        HttpClient client, string token, string hostname, int organizationId,
        byte[] file, string filename = "certificate.cer")
    {
        using var body = new MultipartFormDataContent();
        body.Add(new StringContent(token), "__RequestVerificationToken");
        body.Add(new StringContent(hostname), "TargetHostname");
        body.Add(new StringContent(organizationId.ToString()), "OrganizationId");
        body.Add(new StringContent("Uploaded from automated test"), "Description");
        body.Add(new ByteArrayContent(file), "CertificateFile", filename);
        return await client.PostAsync("/Certificates/Create", body);
    }

    [Theory]
    [InlineData("admin", HttpStatusCode.OK)]
    [InlineData("client-a", HttpStatusCode.OK)]
    [InlineData("client-inactive", HttpStatusCode.Forbidden)]
    [InlineData("client-no-org", HttpStatusCode.Forbidden)]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    public async Task CreateForm_RespectsRoleAndOrganization(
        string? userId, HttpStatusCode expected)
    {
        using var f = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(f, userId);
        Assert.Equal(expected, (await client.GetAsync("/Certificates/Create")).StatusCode);
    }

    [Theory]
    [InlineData("invalid.txt", "api.alpha.test")]
    [InlineData("invalid.cer", "api.alpha.test")]
    [InlineData("invalid.pem", "api.alpha.test")]
    [InlineData("invalid.cer", "api.beta.test")]
    public async Task Upload_InvalidFile_DoesNotSave(
        string filename, string hostname)
    {
        using var f = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(f, "client-a");
        var token = await PortalTestHttp.Token(client, "/Certificates/Create");
        using var response = await Upload(client, token, hostname, 2,
            new byte[] { 1, 2, 3, 4 }, filename);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(2, await db.CertificateSubmissions.CountAsync());
        Assert.Empty(await db.CertificateAuditEvents.ToListAsync());
    }

    [Fact]
    public async Task Client_ValidUpload_IgnoresForgedOrganization_AndSavesAudit()
    {
        using var f = new TenantIsolationWebFactory();
        using var client = PortalTestHttp.Client(f, "client-a");
        var token = await PortalTestHttp.Token(client, "/Certificates/Create");
        const string host = "new.alpha.test";
        var data = CertificateFor(host);

        using var response = await Upload(client, token, host, 2, data);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var cert = await db.CertificateSubmissions.SingleAsync(
            c => c.TargetHostname == host);
        try
        {
            Assert.Equal(1, cert.OrganizationId);
            Assert.Equal("client-a", cert.UploadedByUserId);
            Assert.Equal(CertificateStatus.Submitted, cert.Status);
            Assert.Equal(host, cert.TargetHostname);
            Assert.NotNull(cert.StorageKey);
            var audit = await db.CertificateAuditEvents.SingleAsync(
                a => a.CertificateSubmissionId == cert.Id);
            Assert.Equal(CertificateAuditEventType.Submitted, audit.EventType);
            Assert.Equal(1, audit.OrganizationId);
            Assert.Equal("client-a", audit.PerformedByUserId);

            // След запис проверяваме реално изтегляне и чужд достъп.
            using var download = await client.GetAsync(
                "/Certificates/Download/" + cert.Id);
            Assert.Equal(HttpStatusCode.OK, download.StatusCode);
            Assert.Equal(data, await download.Content.ReadAsByteArrayAsync());

            using var otherClient = PortalTestHttp.Client(f, "client-b");
            Assert.Equal(HttpStatusCode.NotFound,
                (await otherClient.GetAsync(
                    "/Certificates/Download/" + cert.Id)).StatusCode);

            // Проверяваме презареждане на Details.
            Assert.Contains(host,
                await PortalTestHttp.Html(client,
                    "/Certificates/Details/" + cert.Id));
        }
        finally
        {
            // Премахваме временно записания файл след теста.
            if (cert.StorageKey != null)
            {
                var physicalPath = Path.Combine(
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.LocalApplicationData),
                    "SecureCertPortal", "Certificates", cert.StorageKey);
                if (File.Exists(physicalPath))
                    File.Delete(physicalPath);
            }
        }
    }

    [Fact]
    public async Task Admin_CanUploadToAnotherActiveOrganization()
    {
        using var f = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(f, "admin");
        var token = await PortalTestHttp.Token(admin, "/Certificates/Create");
        const string hostname = "new.beta.test";
        using var response = await Upload(
            admin, token, hostname, 2, CertificateFor(hostname));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var cert = await db.CertificateSubmissions.SingleAsync(
            c => c.TargetHostname == hostname);
        try
        {
            Assert.Equal(2, cert.OrganizationId);
            Assert.Equal("admin", cert.UploadedByUserId);
            Assert.True(await db.CertificateAuditEvents.AnyAsync(
                a => a.CertificateSubmissionId == cert.Id &&
                a.EventType == CertificateAuditEventType.Submitted));
        }
        finally
        {
            if (cert.StorageKey != null)
            {
                var file = Path.Combine(
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.LocalApplicationData),
                    "SecureCertPortal", "Certificates", cert.StorageKey);
                if (File.Exists(file)) File.Delete(file);
            }
        }
    }

    [Fact]
    public async Task Admin_CannotUploadToInactiveOrganization()
    {
        using var f = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(f, "admin");
        var token = await PortalTestHttp.Token(admin, "/Certificates/Create");
        using var response = await Upload(
            admin, token, "new.beta.test", 3, CertificateFor("new.beta.test"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(2, await db.CertificateSubmissions.CountAsync());
    }

    [Fact]
    public async Task Upload_MissingFile_DoesNotSave()
    {
        using var f = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(f, "admin");
        var token = await PortalTestHttp.Token(admin, "/Certificates/Create");
        using var response = await PortalTestHttp.Post(
            admin, "/Certificates/Create", token,
            ("OrganizationId", "1"), ("TargetHostname", "api.alpha.test"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(2, await db.CertificateSubmissions.CountAsync());
    }

    [Fact]
    public async Task Upload_NoCsrf_DoesNotSave()
    {
        using var f = new TenantIsolationWebFactory();
        using var admin = PortalTestHttp.Client(f, "admin");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("api.alpha.test"), "TargetHostname");
        form.Add(new StringContent("1"), "OrganizationId");
        using var response = await admin.PostAsync("/Certificates/Create", form);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Delete_SubmittedCertificate_RetainsAuditWithoutCertificateForeignKey()
    {
        using var f = new TenantIsolationWebFactory();
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.CertificateAuditEvents.Add(new CertificateAuditEvent
            {
                CertificateSubmissionId = 101,
                OrganizationId = 1,
                TargetHostname = "api.alpha.test",
                PerformedByUserId = "client-a",
                EventType = CertificateAuditEventType.Submitted
            });
            await db.SaveChangesAsync();
        }

        using var client = PortalTestHttp.Client(f, "client-a");
        var token = await PortalTestHttp.Token(client, "/Certificates/Delete/101");
        using var response = await PortalTestHttp.Post(
            client, "/Certificates/Delete/101", token);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope2 = f.Services.CreateScope();
        var db2 = scope2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db2.CertificateSubmissions.AnyAsync(c => c.Id == 101));
        var retained = await db2.CertificateAuditEvents.SingleAsync();
        Assert.Null(retained.CertificateSubmissionId);
        Assert.Equal("api.alpha.test", retained.TargetHostname);
    }

    [Theory]
    [InlineData(CertificateStatus.Approved)]
    [InlineData(CertificateStatus.Rejected)]
    [InlineData(CertificateStatus.UnderReview)]
    public async Task ProcessedCertificate_CannotBeEditedOrDeleted(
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

        using var client = PortalTestHttp.Client(f, "client-a");
        Assert.Equal(HttpStatusCode.Conflict,
            (await client.GetAsync("/Certificates/Edit/101")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await client.GetAsync("/Certificates/Delete/101")).StatusCode);
    }
}
