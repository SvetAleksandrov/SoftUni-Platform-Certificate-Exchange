namespace SecureCertPortal.E2E.Tests;

using Microsoft.Playwright;
using Xunit;

public sealed class VisualLayoutTests
{
    // Структурни визуални проверки плюс реални screenshot артефакти.
    // Baseline pixel comparison е опционално: одобрените снимки трябва
    // първо да бъдат създадени на една и съща ОС/браузър.
    [Theory]
    [InlineData(1440, 900, "desktop")]
    [InlineData(1280, 800, "compact-desktop")]
    [InlineData(768, 1024, "tablet")]
    [InlineData(390, 844, "mobile")]
    [InlineData(320, 700, "small-mobile")]
    public async Task CertificateList_IsUsableAndCaptured(
        int width, int height, string label)
    {
        await using var test = await BrowserTestSession.StartAsync(
            "admin", width, height);
        await test.Page.GotoAsync(test.Url("/Certificates"));

        var title = test.Page.GetByRole(AriaRole.Heading,
            new() { Name = "Certificate Management" });
        Assert.True(await title.IsVisibleAsync());

        // Търсене и филтри са видими при всички размери.
        Assert.True(await test.Page.Locator(
            "input[name='hostnameSearch']").IsVisibleAsync());
        Assert.True(await test.Page.Locator(
            "select[name='groupBy']").IsVisibleAsync());

        // Нито страницата, нито контейнерът със сертификати
        // трябва да изискват хоризонтален скрол.
        var pageOverflows = await test.Page.EvaluateAsync<bool>(
            "() => document.documentElement.scrollWidth > window.innerWidth + 2");
        Assert.False(pageOverflows);

        var tableOverflows = await test.Page.Locator(
            ".certificates-table-container").EvaluateAsync<bool>(
                "(element) => element.scrollWidth > element.clientWidth + 2");
        Assert.False(tableOverflows);

        // Всичките 7 полета остават видими при всеки viewport.
        var row = test.Page.Locator("tr.certificate-row").First;
        foreach (var field in new[]
        {
            "Organization", "Hostname", "Valid From", "Valid To",
            "Status", "Submitted At", "Actions"
        })
        {
            Assert.True(await row.Locator($"td[data-label='{field}']")
                .IsVisibleAsync(), $"Missing visible field: {field}");
        }

        // При тесен екран редовете стават карти, не широка таблица.
        if (width < 1400)
        {
            var isCard = await row.EvaluateAsync<bool>(
                "(element) => getComputedStyle(element).display === 'block'");
            Assert.True(isCard);
        }

        var directory = Path.Combine(
            AppContext.BaseDirectory, "VisualResults");
        Directory.CreateDirectory(directory);
        var actual = Path.Combine(directory,
            $"certificates-{label}.png");

        await test.Page.ScreenshotAsync(new()
        {
            Path = actual,
            FullPage = true,
            Animations = ScreenshotAnimations.Disabled
        });

        // Само при изрично включване сравняваме с одобрена снимка.
        // Без baseline не твърдим, че pixel regression е тествана.
        if (Environment.GetEnvironmentVariable(
            "SECURECERT_CHECK_VISUAL_BASELINES") == "1")
        {
            var baseline = Path.Combine(
                AppContext.BaseDirectory, "VisualBaselines",
                $"certificates-{label}.png");
            Assert.True(File.Exists(baseline),
                $"Missing baseline: {baseline}. Approve a screenshot first.");
            Assert.Equal(
                await File.ReadAllBytesAsync(baseline),
                await File.ReadAllBytesAsync(actual));
        }
    }

    [Theory]
    [InlineData("/Organizations", "Organization Management")]
    [InlineData("/Users", "User Management")]
    [InlineData("/Certificates/Create", "Upload SSL/TLS Certificate")]
    public async Task AdminPagesHaveVisibleMainHeading(string path, string heading)
    {
        await using var test = await BrowserTestSession.StartAsync("admin");
        await test.Page.GotoAsync(test.Url(path));
        Assert.True(await test.Page.GetByRole(
            AriaRole.Heading, new() { Name = heading }).IsVisibleAsync());
    }
}
