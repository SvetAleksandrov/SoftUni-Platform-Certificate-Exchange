namespace SecureCertPortal.E2E.Tests;

using Microsoft.Playwright;
using Xunit;

// 37.5 — истинско ASP.NET Identity authentication, не X-Test-User.
// Всеки тест има собствена SQLite база и собствен browser context.
public sealed class RealIdentityBrowserTests
{
    [Fact]
    public async Task Anonymous_ProtectedPage_RedirectsToRealLogin()
    {
        await using var test = await BrowserTestSession.StartWithRealIdentityAsync();
        await test.Page.GotoAsync(test.Url("/Certificates"));

        Assert.Contains("/Account/Login", test.Page.Url);
        Assert.True(await test.Page.Locator("input[name='Email']").IsVisibleAsync());
        Assert.False(await HasIdentityCookieAsync(test.Page));
    }

    [Fact]
    public async Task InvalidCredentials_DoNotIssueIdentityCookie()
    {
        await using var test = await BrowserTestSession.StartWithRealIdentityAsync();
        await EnterCredentialsAsync(test,
            RealIdentityWebFactory.ClientEmail, "IncorrectPassword123!");

        Assert.Contains("/Account/Login", test.Page.Url);
        Assert.True(await test.Page.GetByText("Invalid email or password.")
            .IsVisibleAsync());
        Assert.False(await HasIdentityCookieAsync(test.Page));
    }

    [Fact]
    public async Task RealClientCookie_SeesOwnCertificates_ButNotOtherTenantOrAdmin()
    {
        await using var test = await BrowserTestSession.StartWithRealIdentityAsync();
        await EnterCredentialsAsync(test,
            RealIdentityWebFactory.ClientEmail, RealIdentityWebFactory.Password);

        await test.Page.WaitForURLAsync("**/");
        Assert.True(await HasIdentityCookieAsync(test.Page));
        Assert.True(await test.Page.GetByText("Client", new() { Exact = true })
            .First.IsVisibleAsync());

        await test.Page.GotoAsync(test.Url("/Certificates"));
        var data = await test.Page.Locator("table tbody").InnerTextAsync();
        Assert.Contains("identity.alpha.test", data);
        Assert.DoesNotContain("identity.beta.test", data);

        var denied = await test.Page.GotoAsync(test.Url("/Organizations"));
        Assert.NotNull(denied);
        Assert.Equal(403, denied.Status);
        Assert.False(await test.Page.GetByText("Organization Management")
            .IsVisibleAsync());
    }

    [Fact]
    public async Task RealAdminCookie_GrantsAdminPages_LogoutRevokesAccess()
    {
        await using var test = await BrowserTestSession.StartWithRealIdentityAsync();
        await EnterCredentialsAsync(test,
            RealIdentityWebFactory.AdminEmail, RealIdentityWebFactory.Password);

        await test.Page.WaitForURLAsync("**/");
        Assert.True(await HasIdentityCookieAsync(test.Page));

        await test.Page.GotoAsync(test.Url("/Organizations"));
        Assert.True(await test.Page.GetByRole(AriaRole.Heading,
            new() { Name = "Organization Management" }).IsVisibleAsync());

        await test.Page.GetByRole(AriaRole.Button,
            new() { Name = "Logout" }).ClickAsync();
        await test.Page.WaitForURLAsync("**/");
        Assert.False(await HasIdentityCookieAsync(test.Page));

        await test.Page.GotoAsync(test.Url("/Organizations"));
        Assert.Contains("/Account/Login", test.Page.Url);
    }

    [Fact]
    public async Task FirstLogin_CannotBypassPasswordChangeByTypingProtectedUrl()
    {
        await using var test = await BrowserTestSession.StartWithRealIdentityAsync();
        await EnterCredentialsAsync(test,
            RealIdentityWebFactory.FirstLoginEmail,
            RealIdentityWebFactory.Password);

        await test.Page.WaitForURLAsync("**/Account/ChangePassword");
        Assert.True(await HasIdentityCookieAsync(test.Page));

        await test.Page.GotoAsync(test.Url("/Certificates"));
        Assert.EndsWith("/Account/ChangePassword", test.Page.Url);

        await test.Page.GotoAsync(test.Url("/Organizations"));
        Assert.EndsWith("/Account/ChangePassword", test.Page.Url);

        Assert.True(await test.Page.Locator("input[name='CurrentPassword']")
            .IsVisibleAsync());
    }

    [Fact]
    public async Task FirstLogin_WrongCurrentPassword_KeepsAccountRestricted()
    {
        await using var test = await BrowserTestSession.StartWithRealIdentityAsync();
        await EnterCredentialsAsync(test,
            RealIdentityWebFactory.FirstLoginEmail,
            RealIdentityWebFactory.Password);
        await test.Page.WaitForURLAsync("**/Account/ChangePassword");

        await FillPasswordChangeAsync(test.Page, "WrongCurrentPass123!",
            RealIdentityWebFactory.NewPassword);
        await test.Page.GetByRole(AriaRole.Button,
            new() { Name = "Change Password" }).ClickAsync();

        Assert.EndsWith("/Account/ChangePassword", test.Page.Url);
        await test.Page.GotoAsync(test.Url("/Certificates"));
        // Изчакваме сървърния redirect преди проверката (без race condition).
        await test.Page.WaitForURLAsync("**/Account/ChangePassword");
        Assert.EndsWith("/Account/ChangePassword", test.Page.Url);
    }

    [Fact]
    public async Task FirstLogin_ChangesPassword_RefreshesCookie_OldPasswordStopsWorking()
    {
        await using var test = await BrowserTestSession.StartWithRealIdentityAsync();
        await EnterCredentialsAsync(test,
            RealIdentityWebFactory.FirstLoginEmail,
            RealIdentityWebFactory.Password);
        await test.Page.WaitForURLAsync("**/Account/ChangePassword");

        await FillPasswordChangeAsync(test.Page,
            RealIdentityWebFactory.Password, RealIdentityWebFactory.NewPassword);
        await test.Page.GetByRole(AriaRole.Button,
            new() { Name = "Change Password" }).ClickAsync();

        await test.Page.WaitForURLAsync("**/Certificates");
        Assert.True(await HasIdentityCookieAsync(test.Page));
        Assert.Contains("identity.alpha.test",
            await test.Page.Locator("table tbody").InnerTextAsync());

        // След Logout старата временна парола вече не работи.
        await test.Page.GetByRole(AriaRole.Button,
            new() { Name = "Logout" }).ClickAsync();
        await test.Page.WaitForURLAsync("**/");
        await test.Page.GotoAsync(test.Url("/Account/Login"));

        await EnterCredentialsAsync(test,
            RealIdentityWebFactory.FirstLoginEmail,
            RealIdentityWebFactory.Password);
        Assert.Contains("/Account/Login", test.Page.Url);
        Assert.True(await test.Page.GetByText("Invalid email or password.")
            .IsVisibleAsync());

        // Новата парола води директно към Home, а не обратно към ChangePassword.
        await EnterCredentialsAsync(test,
            RealIdentityWebFactory.FirstLoginEmail,
            RealIdentityWebFactory.NewPassword);
        await test.Page.WaitForURLAsync("**/");
        Assert.True(await HasIdentityCookieAsync(test.Page));
        Assert.False(test.Page.Url.Contains("ChangePassword",
            StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task FirstLogin_CanLogoutWithoutChangingPassword()
    {
        await using var test = await BrowserTestSession.StartWithRealIdentityAsync();
        await EnterCredentialsAsync(test,
            RealIdentityWebFactory.FirstLoginEmail,
            RealIdentityWebFactory.Password);
        await test.Page.WaitForURLAsync("**/Account/ChangePassword");

        await test.Page.GetByRole(AriaRole.Button,
            new() { Name = "Logout" }).Last.ClickAsync();
        await test.Page.WaitForURLAsync("**/");

        Assert.False(await HasIdentityCookieAsync(test.Page));
        await test.Page.GotoAsync(test.Url("/Certificates"));
        Assert.Contains("/Account/Login", test.Page.Url);
    }

    [Fact]
    public async Task Login_LocalReturnUrl_IsHonored()
    {
        await using var test = await BrowserTestSession.StartWithRealIdentityAsync();
        await test.Page.GotoAsync(test.Url(
            "/Account/Login?returnUrl=%2FCertificates%3FhostnameSearch%3Didentity.alpha.test"));

        await EnterCredentialsAsync(test,
            RealIdentityWebFactory.ClientEmail, RealIdentityWebFactory.Password);
        // Точният път трябва да бъде /Certificates, не Login с
        // ReturnUrl в query string (който също съдържа "Certificates").
        var destination = new Uri(test.Page.Url);
        Assert.Equal("/Certificates", destination.AbsolutePath);
        Assert.Contains("hostnameSearch=identity.alpha.test",
            Uri.UnescapeDataString(destination.Query));

        Assert.True(await HasIdentityCookieAsync(test.Page));
        var tableCount = await test.Page.Locator("table tbody").CountAsync();
        Assert.True(tableCount > 0,
            $"ReturnUrl page did not render a certificate table. " +
            $"Final URL: {test.Page.Url}; HTML: {await test.Page.ContentAsync()}");
        Assert.Contains("identity.alpha.test",
            await test.Page.Locator("table tbody").InnerTextAsync());
    }

    [Fact]
    public async Task Login_ExternalReturnUrl_IsIgnored()
    {
        await using var test = await BrowserTestSession.StartWithRealIdentityAsync();
        await test.Page.GotoAsync(test.Url(
            "/Account/Login?returnUrl=https%3A%2F%2Fexample.com%2Fbad"));

        await EnterCredentialsAsync(test,
            RealIdentityWebFactory.ClientEmail, RealIdentityWebFactory.Password);
        await test.Page.WaitForURLAsync("**/");

        Assert.True(await HasIdentityCookieAsync(test.Page));
        Assert.StartsWith(test.BaseUrl, test.Page.Url);
        Assert.DoesNotContain("example.com", test.Page.Url);
    }

    [Fact]
    public async Task AuthenticatedLogout_WithoutCsrfToken_IsRejectedAndCookiePersists()
    {
        await using var test = await BrowserTestSession.StartWithRealIdentityAsync();
        await EnterCredentialsAsync(test,
            RealIdentityWebFactory.ClientEmail, RealIdentityWebFactory.Password);
        await test.Page.WaitForURLAsync("**/");

        // Формата изисква Anti-Forgery, независимо от валидната Identity cookie.
        var code = await test.Page.EvaluateAsync<int>(
            "() => fetch('/Account/Logout', {" +
            "method:'POST', credentials:'same-origin'," +
            "headers:{'Content-Type':'application/x-www-form-urlencoded'}," +
            "body:''}).then(response => response.status)");
        Assert.Equal(400, code);
        Assert.True(await HasIdentityCookieAsync(test.Page));

        await test.Page.GotoAsync(test.Url("/Certificates"));
        Assert.Contains("identity.alpha.test",
            await test.Page.Locator("table tbody").InnerTextAsync());
    }

    [Fact]
    public async Task ExpiredRealIdentityCookie_RedirectsToLogin()
    {
        await using var test = await BrowserTestSession.StartWithRealIdentityAsync(
            shortSession: true);
        await EnterCredentialsAsync(test,
            RealIdentityWebFactory.ClientEmail, RealIdentityWebFactory.Password);
        await test.Page.WaitForURLAsync("**/");

        Assert.True(await HasIdentityCookieAsync(test.Page));
        // Тестовата Cookie ExpireTimeSpan е 2 секунди, SlidingExpiration=false.
        await Task.Delay(TimeSpan.FromSeconds(5));

        await test.Page.GotoAsync(test.Url("/Certificates"));
        Assert.Contains("/Account/Login", test.Page.Url);
    }

    private static async Task EnterCredentialsAsync(
        BrowserTestSession test, string email, string password)
    {
        var page = test.Page;

        // Нов браузър започва от about:blank. Първо отваряме
        // истинската MVC Login форма с Anti-Forgery token.
        // Не променяме URL-а при тестовете за returnUrl.
        if (page.Url == "about:blank")
            await page.GotoAsync(test.Url("/Account/Login"));

        await page.Locator("input[name='Email']").FillAsync(email);
        await page.Locator("input[name='Password']").FillAsync(password);
        await page.GetByRole(AriaRole.Button,
            new() { Name = "Login", Exact = true }).ClickAsync();
    }

    private static async Task FillPasswordChangeAsync(
        IPage page, string current, string updated)
    {
        await page.Locator("input[name='CurrentPassword']").FillAsync(current);
        await page.Locator("input[name='NewPassword']").FillAsync(updated);
        await page.Locator("input[name='ConfirmPassword']").FillAsync(updated);
    }

    private static async Task<bool> HasIdentityCookieAsync(IPage page)
    {
        var cookies = await page.Context.CookiesAsync();
        return cookies.Any(cookie =>
            cookie.Name.StartsWith(".AspNetCore.Identity.Application",
                StringComparison.Ordinal));
    }
}
