namespace SoftUni_Platform_Certificate_Exchange.Tests;

using System.Net;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

// Общи HTTP помощници: истински маршрути, реални Anti-Forgery токени,
// без реален SQL Server или мрежова връзка към външен сайт.
public static class PortalTestHttp
{
    public const string Password = "StrongPassword123!";

    // Запазваме RowVersion от отворената GET форма за следващия POST.
    private static readonly ConditionalWeakTable<HttpClient, Dictionary<string, string>>
        FormVersions = new();

    public static HttpClient Client(
        TenantIsolationWebFactory factory, string? userId)
    {
        var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                BaseAddress = new Uri("https://localhost")
            });

        if (userId != null)
            client.DefaultRequestHeaders.Add("X-Test-User", userId);

        return client;
    }

    // Взимаме token от GET страницата със същия HttpClient.
    // Браузърът и сървърът споделят Anti-Forgery cookie.
    public static async Task<string> Token(
        HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var html = await response.Content.ReadAsStringAsync();
        var match = Regex.Match(
            html,
            @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");

        Assert.True(match.Success, $"CSRF token not found: {path}");

        var version = Regex.Match(html,
            @"name=""RowVersion""[^>]*value=""([^""]*)""");
        if (version.Success)
        {
            FormVersions.GetOrCreateValue(client)[path] =
                WebUtility.HtmlDecode(version.Groups[1].Value);
        }

        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    public static Task<HttpResponseMessage> Post(
        HttpClient client, string path, string token,
        params (string Key, string Value)[] values)
    {
        var data = new List<KeyValuePair<string, string>>
        {
            new("__RequestVerificationToken", token)
        };

        data.AddRange(values.Select(x =>
            new KeyValuePair<string, string>(x.Key, x.Value)));

        // Симулираме hidden input RowVersion, изпратен от браузъра.
        if (!values.Any(v => v.Key == "RowVersion") &&
            FormVersions.TryGetValue(client, out var versions) &&
            versions.TryGetValue(path, out var version))
        {
            data.Add(new("RowVersion", version));
        }

        return client.PostAsync(path, new FormUrlEncodedContent(data));
    }

    public static async Task<string> Html(
        HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }
}
