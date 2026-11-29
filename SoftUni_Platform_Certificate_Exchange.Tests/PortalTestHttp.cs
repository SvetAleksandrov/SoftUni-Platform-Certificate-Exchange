namespace SoftUni_Platform_Certificate_Exchange.Tests;

using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

// Общи HTTP помощници: истински маршрути, реални Anti-Forgery токени,
// без реален SQL Server или мрежова връзка към външен сайт.
public static class PortalTestHttp
{
    public const string Password = "StrongPassword123!";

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
