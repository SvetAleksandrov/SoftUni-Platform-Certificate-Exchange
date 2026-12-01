namespace SecureCertPortal.E2E.Tests;

using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.Testing;
using SoftUni_Platform_Certificate_Exchange.Controllers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using SoftUni_Platform_Certificate_Exchange.Tests;

// Playwright изисква реален TCP адрес. WebApplicationFactory обслужва
// заявки само в паметта. Този малък локален HTTPS proxy ги свързва.
// Базата остава отделна SQLite база, създадена от test factory.
public sealed class BrowserTestSession : IAsyncDisposable
{
    private readonly WebApplicationFactory<CertificatesController> _factory;
    private readonly HttpClient _backend;
    private readonly WebApplication _proxy;
    private readonly X509Certificate2 _proxyCertificate;
    private readonly IPlaywright _playwright;
    private readonly IBrowser _browser;
    private readonly IBrowserContext _context;

    public IPage Page { get; }
    public string BaseUrl { get; }

    private BrowserTestSession(
        WebApplicationFactory<CertificatesController> factory, HttpClient backend,
        WebApplication proxy, X509Certificate2 proxyCertificate,
        IPlaywright playwright, IBrowser browser, IBrowserContext context,
        IPage page, string baseUrl)
    {
        _factory = factory;
        _backend = backend;
        _proxy = proxy;
        _proxyCertificate = proxyCertificate;
        _playwright = playwright;
        _browser = browser;
        _context = context;
        Page = page;
        BaseUrl = baseUrl;
    }

    public static Task<BrowserTestSession> StartAsync(
        string? userId = "admin", int width = 1440, int height = 900,
        Action<TenantIsolationWebFactory>? arrangeData = null)
    {
        var factory = new TenantIsolationWebFactory();
        arrangeData?.Invoke(factory);
        return StartWithFactoryAsync(factory, userId, width, height);
    }

    // Тук няма фиктивен authentication handler или X-Test-User заглавка.
    // Действителният ASP.NET Identity издава и валидира cookie сесията.
    public static Task<BrowserTestSession> StartWithRealIdentityAsync(
        bool shortSession = false, int width = 1440, int height = 900) =>
        StartWithFactoryAsync(new RealIdentityWebFactory(shortSession),
            userId: null, width, height);

    private static async Task<BrowserTestSession> StartWithFactoryAsync(
        WebApplicationFactory<CertificatesController> factory,
        string? userId, int width, int height)
    {
        // Няма автоматично следване на redirects и няма скрит cookie jar.
        // Така HTML браузърът сам управлява истинските си cookies.
        var backend = factory.CreateClient(
            new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = false,
                HandleCookies = false
            });

        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest(
            "CN=localhost", rsa, HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("localhost");
        req.CertificateExtensions.Add(san.Build());
        var cert = req.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddMinutes(-5),
            DateTimeOffset.UtcNow.AddDays(1));

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Production"
        });
        builder.WebHost.ConfigureKestrel(options =>
            options.Listen(IPAddress.Loopback, 0,
                listen => listen.UseHttps(cert)));
        var proxy = builder.Build();

        proxy.Run(async http =>
        {
            // Препращаме същите path, query, method, headers и body.
            var target = new Uri(
                "https://localhost" + http.Request.Path + http.Request.QueryString);
            using var request = new HttpRequestMessage(
                new HttpMethod(http.Request.Method), target);

            var hasBody = http.Request.ContentLength > 0 ||
                http.Request.Headers.ContainsKey("Transfer-Encoding");
            if (hasBody)
                request.Content = new StreamContent(http.Request.Body);

            foreach (var header in http.Request.Headers)
            {
                // Host е адресът на локалния proxy и не е валиден за TestServer.
                if (header.Key.Equals("Host", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!request.Headers.TryAddWithoutValidation(
                    header.Key, header.Value.ToArray()))
                {
                    if (request.Content != null)
                        request.Content.Headers.TryAddWithoutValidation(
                            header.Key, header.Value.ToArray());
                }
            }

            using var response = await backend.SendAsync(
                request, HttpCompletionOption.ResponseHeadersRead,
                http.RequestAborted);
            http.Response.StatusCode = (int)response.StatusCode;

            foreach (var header in response.Headers.Concat(response.Content.Headers))
            {
                if (header.Key.Equals("Transfer-Encoding",
                    StringComparison.OrdinalIgnoreCase) ||
                    header.Key.Equals("Connection",
                    StringComparison.OrdinalIgnoreCase))
                    continue;

                // Cookie Authentication може да върне абсолютен redirect към
                // https://localhost (адреса на TestServer). Браузърът обаче
                // трябва да остане на реалния HTTPS proxy с произволния порт.
                if (header.Key.Equals("Location",
                    StringComparison.OrdinalIgnoreCase) &&
                    Uri.TryCreate(header.Value.FirstOrDefault(),
                        UriKind.Absolute, out var redirect) &&
                    // Root-relative redirects can be interpreted as file:// URIs.
                    // Rewrite only real HTTP(S) redirects to the internal host.
                    (redirect.Scheme == Uri.UriSchemeHttp ||
                     redirect.Scheme == Uri.UriSchemeHttps) &&
                    redirect.IsLoopback)
                {
                    var publicOrigin = $"{http.Request.Scheme}://{http.Request.Host}";
                    http.Response.Headers.Location = publicOrigin +
                        redirect.PathAndQuery + redirect.Fragment;
                    continue;
                }

                http.Response.Headers[header.Key] = header.Value.ToArray();
            }

            http.Response.Headers.Remove("transfer-encoding");
            await response.Content.CopyToAsync(http.Response.Body);
        });

        await proxy.StartAsync();
        var addresses = proxy.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>();
        var address = addresses?.Addresses.SingleOrDefault()
            ?? throw new InvalidOperationException("HTTPS test proxy did not start.");

        var playwright = await Playwright.CreateAsync();
        // По подразбиране използваме Chromium; Firefox/WebKit се активират
        // чрез SECURECERT_E2E_BROWSER=firefox / webkit.
        var browserName = Environment.GetEnvironmentVariable(
            "SECURECERT_E2E_BROWSER")?.ToLowerInvariant() ?? "chromium";
        var engine = browserName switch
        {
            "firefox" => playwright.Firefox,
            "webkit" => playwright.Webkit,
            _ => playwright.Chromium
        };
        var browser = await engine.LaunchAsync(new()
        {
            Headless = true
        });
        var context = await browser.NewContextAsync(new()
        {
            IgnoreHTTPSErrors = true,
            ViewportSize = new() { Width = width, Height = height },
            ExtraHTTPHeaders = userId == null
                ? new Dictionary<string, string>()
                : new Dictionary<string, string> { ["X-Test-User"] = userId }
        });
        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(10000);

        return new BrowserTestSession(factory, backend, proxy, cert,
            playwright, browser, context, page, address);
    }

    public string Url(string relativePath) =>
        BaseUrl.TrimEnd('/') + "/" + relativePath.TrimStart('/');

    public async ValueTask DisposeAsync()
    {
        await _context.DisposeAsync();
        await _browser.DisposeAsync();
        _playwright.Dispose();
        await _proxy.StopAsync();
        await _proxy.DisposeAsync();
        _backend.Dispose();
        _factory.Dispose();
        _proxyCertificate.Dispose();
    }
}
