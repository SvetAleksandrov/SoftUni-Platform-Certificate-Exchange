namespace SecureCertPortal.E2E.Tests;

using Microsoft.Playwright;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SoftUni_Platform_Certificate_Exchange.Data;
using SoftUni_Platform_Certificate_Exchange.Models;
using Xunit;

public sealed class BrowserWorkflowTests
{
    [Fact]
    public async Task LiveSearch_FiltersRows_WithoutFullReload()
    {
        await using var test = await BrowserTestSession.StartAsync("admin");
        await test.Page.GotoAsync(test.Url("/Organizations"));

        // Улавяме стария DOM. При Live Search браузърът остава на същата страница.
        var search = test.Page.Locator("input[name='organizationSearch']");
        await search.FillAsync("Alpha");
        await test.Page.WaitForURLAsync("**organizationSearch=Alpha*");
        await test.Page.Locator("table tbody").GetByText("Alpha Ltd").WaitForAsync();
        Assert.DoesNotContain("Beta Ltd",
            await test.Page.Locator("table tbody").InnerTextAsync());

        await search.FillAsync("");
        await test.Page.WaitForURLAsync("**organizationSearch=*");
        await test.Page.Locator("table tbody").GetByText("Beta Ltd").WaitForAsync();
    }

    [Fact]
    public async Task RapidTyping_OnlyLatestSearchIsDisplayed()
    {
        await using var test = await BrowserTestSession.StartAsync("admin");
        await test.Page.GotoAsync(test.Url("/Organizations"));
        var search = test.Page.Locator("input[name='organizationSearch']");

        // Не чакаме предишните fetch заявки: AbortController и requestVersion
        // трябва да предотвратят показването на остарели резултати.
        await search.FillAsync("Beta");
        await search.FillAsync("Alpha");
        await test.Page.WaitForURLAsync("**organizationSearch=Alpha*");
        await test.Page.Locator("table tbody").GetByText("Alpha Ltd").WaitForAsync();
        Assert.DoesNotContain("Beta Ltd",
            await test.Page.Locator("table tbody").InnerTextAsync());
    }

    [Fact]
    public async Task GroupByAndStatus_ApplyImmediatelyAndPersistOnReload()
    {
        await using var test = await BrowserTestSession.StartAsync("admin");
        await test.Page.GotoAsync(test.Url("/Organizations"));

        await test.Page.Locator("select[name='statusSearch']").SelectOptionAsync("inactive");
        await test.Page.WaitForURLAsync("**statusSearch=inactive*");
        await test.Page.Locator("table tbody").GetByText("Inactive Ltd").WaitForAsync();
        Assert.DoesNotContain("Alpha Ltd",
            await test.Page.Locator("table tbody").InnerTextAsync());

        await test.Page.Locator("select[name='groupBy']").SelectOptionAsync("status");
        await test.Page.WaitForURLAsync("**groupBy=status*");

        await test.Page.ReloadAsync();
        Assert.Equal("inactive",
            await test.Page.Locator("select[name='statusSearch']").InputValueAsync());
        Assert.Equal("status",
            await test.Page.Locator("select[name='groupBy']").InputValueAsync());
    }

    [Fact]
    public async Task CertificateSearch_RespectsClientOrganization()
    {
        await using var test = await BrowserTestSession.StartAsync("client-a");
        await test.Page.GotoAsync(test.Url("/Certificates"));

        Assert.Contains("api.alpha.test",
            await test.Page.Locator("table tbody").InnerTextAsync());
        Assert.DoesNotContain("api.beta.test",
            await test.Page.Locator("table tbody").InnerTextAsync());

        var search = test.Page.Locator("input[name='hostnameSearch']");
        await search.FillAsync("api.beta.test");
        await test.Page.WaitForURLAsync("**hostnameSearch=api.beta.test*");

        await test.Page.GetByText(
            "No certificates match the selected filters.").WaitForAsync();
        Assert.DoesNotContain("api.beta.test",
            await test.Page.Locator("table tbody").InnerTextAsync());
    }

    [Fact]
    public async Task CertificateSortingAndGrouping_UpdatesUrl()
    {
        await using var test = await BrowserTestSession.StartAsync("admin");
        await test.Page.GotoAsync(test.Url("/Certificates"));

        await test.Page.Locator("select[name='groupBy']").SelectOptionAsync("status");
        await test.Page.WaitForURLAsync("**groupBy=status*");
        await test.Page.GetByRole(AriaRole.Button, new() { Name = "Hostname" })
            .ClickAsync();
        await test.Page.WaitForURLAsync("**sort=hostname_*");
        Assert.Contains("groupBy=status", test.Page.Url);
    }

    [Theory]
    [InlineData(390, 844)]
    [InlineData(768, 1024)]
    public async Task Certificates_ResponsiveCards_PreserveFilteringGroupingAndSort(
        int width, int height)
    {
        await using var test = await BrowserTestSession.StartAsync(
            "admin", width, height);
        await test.Page.GotoAsync(test.Url("/Certificates"));

        var input = test.Page.Locator("input[name='hostnameSearch']");
        await input.FillAsync("api.alpha.test");
        await test.Page.WaitForURLAsync("**hostnameSearch=api.alpha.test*");
        await test.Page.Locator("tr.certificate-row").GetByText(
            "api.alpha.test").WaitForAsync();
        Assert.Equal(1, await test.Page.Locator("tr.certificate-row").CountAsync());

        await test.Page.Locator("select[name='groupBy']")
            .SelectOptionAsync("status");
        await test.Page.WaitForURLAsync("**groupBy=status*");
        Assert.True(await test.Page.Locator("tr.certificate-group")
            .First.IsVisibleAsync());

        await test.Page.GetByRole(AriaRole.Button, new() { Name = "Hostname" })
            .ClickAsync();
        await test.Page.WaitForURLAsync("**sort=hostname_*");

        // Live Search не трябва да връща стария хоризонтален scroll.
        var overflows = await test.Page.Locator(
            ".certificates-table-container").EvaluateAsync<bool>(
            "(element) => element.scrollWidth > element.clientWidth + 2");
        Assert.False(overflows);

        await test.Page.GetByRole(AriaRole.Link, new() { Name = "Reset" })
            .ClickAsync();
        Assert.True(await test.Page.Locator("tr.certificate-row").CountAsync() >= 2);
    }

    [Fact]
    public async Task OrganizationForm_CreatesRecordInDatabaseAndAfterRefresh()
    {
        await using var test = await BrowserTestSession.StartAsync("admin");
        await test.Page.GotoAsync(test.Url("/Organizations/Create"));

        await test.Page.Locator("input[name='Name']").FillAsync("Delta Logistics");
        await test.Page.Locator("input[name='RegistrationNumber']").FillAsync("BG100202");
        await test.Page.GetByRole(AriaRole.Button,
            new() { Name = "Create Organization" }).ClickAsync();
        await test.Page.WaitForURLAsync("**/Organizations");

        await test.Page.GetByText("Delta Logistics").WaitForAsync();
        await test.Page.ReloadAsync();
        Assert.Contains("Delta Logistics", await test.Page.ContentAsync());
    }

    [Fact]
    public async Task InvalidOrganizationForm_DoesNotSubmit()
    {
        await using var test = await BrowserTestSession.StartAsync("admin");
        await test.Page.GotoAsync(test.Url("/Organizations/Create"));
        await test.Page.Locator("input[name='Name']").FillAsync("AB");
        await test.Page.GetByRole(AriaRole.Button,
            new() { Name = "Create Organization" }).ClickAsync();

        // HTML/JavaScript и сървърната валидация задържат потребителя.
        Assert.Contains("/Organizations/Create", test.Page.Url);
    }

    [Theory]
    [InlineData("/Organizations")]
    [InlineData("/Users")]
    [InlineData("/Certificates/Review/101")]
    public async Task Client_CannotViewAdminPages(string path)
    {
        await using var test = await BrowserTestSession.StartAsync("client-a");
        var response = await test.Page.GotoAsync(test.Url(path));
        Assert.NotNull(response);
        Assert.Equal(403, response.Status);
    }

    [Fact]
    public async Task RealPagination_ChangesVisibleRows()
    {
        await using var test = await BrowserTestSession.StartAsync(
            "admin", arrangeData: factory =>
            {
                using var scope = factory.Services.CreateScope();
                var db = scope.ServiceProvider
                    .GetRequiredService<ApplicationDbContext>();

                for (var i = 0; i < 13; i++)
                {
                    db.Organizations.Add(new Organization
                    {
                        Name = $"Extra-{i:D2}",
                        IsActive = true
                    });
                }
                db.SaveChanges();
            });

        await test.Page.GotoAsync(test.Url("/Organizations?page=2"));
        Assert.Contains("Extra-",
            await test.Page.Locator("table tbody").InnerTextAsync());
        await test.Page.Locator("a").GetByText("Previous", new()
        { Exact = true }).First.ClickAsync();

        await test.Page.WaitForURLAsync("**page=1*");
        Assert.Contains("Alpha Ltd",
            await test.Page.Locator("table tbody").InnerTextAsync());
    }
}
