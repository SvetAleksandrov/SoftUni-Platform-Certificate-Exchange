namespace SecureCertPortal.E2E.Tests;

using Microsoft.Playwright;
using Xunit;

// Преглед на визуалната йерархия и реалната адаптивност.
// Тестовете не заменят визуално одобрение на screenshot-ите.
public sealed class WorkspaceThemeTests
{
    [Theory]
    [InlineData("/Certificates", ".certificates-table-container", "tr.certificate-row", 390)]
    [InlineData("/Certificates", ".certificates-table-container", "tr.certificate-row", 768)]
    [InlineData("/Certificates", ".certificates-table-container", "tr.certificate-row", 1440)]
    [InlineData("/Organizations", ".portal-list-stage", "tr.organization-row", 390)]
    [InlineData("/Organizations", ".portal-list-stage", "tr.organization-row", 768)]
    [InlineData("/Organizations", ".portal-list-stage", "tr.organization-row", 1440)]
    [InlineData("/Users", ".portal-list-stage", "tr.user-row", 390)]
    [InlineData("/Users", ".portal-list-stage", "tr.user-row", 768)]
    [InlineData("/Users", ".portal-list-stage", "tr.user-row", 1440)]
    public async Task AdminLists_HaveAccessibleRecordsWithoutHorizontalScrolling(
        string path, string stageSelector, string rowSelector, int width)
    {
        await using var test = await BrowserTestSession.StartAsync("admin", width, 900);
        await test.Page.GotoAsync(test.Url(path));

        Assert.True(await test.Page.Locator(".portal-workspace").IsVisibleAsync());
        Assert.True(await test.Page.Locator(rowSelector).First.IsVisibleAsync());

        var documentOverflows = await test.Page.EvaluateAsync<bool>(
            "() => document.documentElement.scrollWidth > innerWidth + 3");
        Assert.False(documentOverflows);

        var stageOverflows = await test.Page.Locator(stageSelector).EvaluateAsync<bool>(
            "(element) => element.scrollWidth > element.clientWidth + 3");
        Assert.False(stageOverflows);

        // Данните са в DOM, включително в мобилния card layout.
        var row = test.Page.Locator(rowSelector).First;
        Assert.True(await row.GetAttributeAsync("class") is not null);
        Assert.True(await row.IsVisibleAsync());
    }

    [Fact]
    public async Task Users_MobileSearchWorksInCardLayout()
    {
        await using var test = await BrowserTestSession.StartAsync("admin", 390, 844);
        await test.Page.GotoAsync(test.Url("/Users"));

        await test.Page.Locator("input[name='emailSearch']").FillAsync("client-a");
        await test.Page.WaitForURLAsync("**emailSearch=client-a*");
        await test.Page.GetByText("client-a@example.test").WaitForAsync();
        Assert.DoesNotContain("client-b@example.test",
            await test.Page.Locator("table tbody").InnerTextAsync());
    }

    [Fact]
    public async Task Organizations_MobileSearchWorksInCardLayout()
    {
        await using var test = await BrowserTestSession.StartAsync("admin", 390, 844);
        await test.Page.GotoAsync(test.Url("/Organizations"));

        await test.Page.Locator("input[name='organizationSearch']").FillAsync("Alpha");
        await test.Page.WaitForURLAsync("**organizationSearch=Alpha*");
        await test.Page.GetByText("Alpha Ltd").WaitForAsync();
        Assert.DoesNotContain("Beta Ltd",
            await test.Page.Locator("table tbody").InnerTextAsync());
    }

    [Theory]
    [InlineData("admin", "Administrator")]
    [InlineData("client-a", "Client")]
    public async Task Navigation_PresentsAuthenticatedRole(string userId, string role)
    {
        await using var test = await BrowserTestSession.StartAsync(userId);
        await test.Page.GotoAsync(test.Url("/"));

        Assert.True(await test.Page.GetByText("SecureCert Portal").First.IsVisibleAsync());
        Assert.True(await test.Page.Locator(".portal-role-pill")
            .GetByText(role).IsVisibleAsync());
        Assert.True(await test.Page.Locator(".portal-home-hero").IsVisibleAsync());
    }

    [Fact]
    public async Task LoginForm_HasModernLayoutWithoutChangingIdentityFields()
    {
        await using var test = await BrowserTestSession.StartAsync(null, 390, 844);
        await test.Page.GotoAsync(test.Url("/Account/Login"));

        Assert.True(await test.Page.Locator(".portal-login-page").IsVisibleAsync());
        Assert.True(await test.Page.Locator("input[name='Email']").IsVisibleAsync());
        Assert.True(await test.Page.Locator("input[name='Password']").IsVisibleAsync());
        Assert.True(await test.Page.GetByRole(AriaRole.Button, new() { Name = "Login" })
            .IsVisibleAsync());
    }
}
