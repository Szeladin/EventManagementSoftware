using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Hosting;
using System.Net;
using System.Text.RegularExpressions;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.WebApp;

[Collection(AppCollection.Name)]
public sealed partial class ProtectionTests(AppFactory factory)
{
    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryToken();

    [GeneratedRegex("'nonce-([^']+)'")]
    private static partial Regex ScriptNonce();

    [LocalDbFact]
    public async Task PagesFilesAndHealthHaveSecurityHeaders()
    {
        var client = factory.ClientFor();
        foreach (var path in new[] { "/", "/favicon.png", "/health" })
        {
            using var response = await client.GetAsync(path);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("SAMEORIGIN", Single(response, "X-Frame-Options"));
            Assert.Equal("nosniff", Single(response, "X-Content-Type-Options"));
            Assert.Equal("strict-origin-when-cross-origin", Single(response, "Referrer-Policy"));
            var policy = Single(response, "Content-Security-Policy");
            Assert.Contains("frame-ancestors 'self'", policy, StringComparison.Ordinal);
            Assert.Contains("default-src 'self'", policy, StringComparison.Ordinal);
            Assert.Contains("object-src 'none'", policy, StringComparison.Ordinal);
            Assert.Contains("camera=()", Single(response, "Permissions-Policy"), StringComparison.Ordinal);
        }
    }

    [LocalDbFact]
    public async Task ImportMapCarriesTheNonceFromThePolicy()
    {
        using var response = await factory.ClientFor().GetAsync("/");
        var html = await response.Content.ReadAsStringAsync();

        var nonce = ScriptNonce().Match(Single(response, "Content-Security-Policy")).Groups[1].Value;
        Assert.NotEmpty(nonce);
        Assert.Contains($"nonce=\"{nonce}\"", html, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task LoginRedirectAlreadyHasSecurityHeaders()
    {
        using var response = await factory.ClientFor().GetAsync("/admin");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("nosniff", Single(response, "X-Content-Type-Options"));
        Assert.Contains("default-src 'self'", Single(response, "Content-Security-Policy"), StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task HealthIsOpenWithoutLogin()
    {
        using var response = await factory.ClientFor().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [LocalDbFact]
    public async Task HealthChecksTheDatabaseAndTheImageFolder()
    {
        var report = await factory.Services.GetRequiredService<HealthCheckService>().CheckHealthAsync();

        Assert.Equal(["database", "images"], report.Entries.Keys.Order());
    }

    [LocalDbFact]
    public async Task EleventhAccountPostWithinMinuteIsRejected()
    {
        var client = factory.ClientFor();
        var page = await client.GetStringAsync("/Account/Login");
        var token = AntiforgeryToken().Match(page).Groups[1].Value;

        var statuses = new List<HttpStatusCode>();
        HttpResponseMessage? last = null;
        for (var i = 0; i < 11; i++)
        {
            last?.Dispose();
            last = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["_handler"] = "login",
                ["Input.Email"] = $"nikt{i}@test.local",
                ["Input.Password"] = "Zle-haslo-123",
            }));
            statuses.Add(last.StatusCode);
        }

        Assert.All(statuses[..10], status => Assert.Equal(HttpStatusCode.OK, status));
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[10]);
        Assert.Equal(TimeSpan.FromSeconds(60), last!.Headers.RetryAfter?.Delta);
        Assert.Equal("text/html", last.Content.Headers.ContentType?.MediaType);
        var rejected = WebUtility.HtmlDecode(await last.Content.ReadAsStringAsync());
        Assert.Contains("<h1 class=\"disp\">Zbyt wiele prób</h1>", rejected, StringComparison.Ordinal);
        Assert.Contains("class=\"btn btn-primary\" href=\"Account/Login\"", rejected, StringComparison.Ordinal);
        Assert.Contains("site-header", rejected, StringComparison.Ordinal);
        last.Dispose();
    }

    [LocalDbFact]
    public async Task ProductionAcceptsOnlyPublicHostAndLocalhost()
    {
        await using var production = factory.WithWebHostBuilder(builder => builder
            .UseEnvironment("Production")
            .UseSetting("App:PublicUrl", "https://wydarzenia.test.local")
            .UseSetting("Email:Host", "smtp.test.local")
            .UseSetting("Email:FromAddress", "no-reply@test.local"));
        var client = production.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        Assert.Equal(HttpStatusCode.OK, await StatusAsync(client, "http://wydarzenia.test.local/health"));
        using var plain = await client.GetAsync(new Uri("http://wydarzenia.test.local/privacy"));
        Assert.Equal("https://wydarzenia.test.local/privacy", plain.Headers.Location?.ToString());
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(client, "https://wydarzenia.test.local/privacy"));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(client, "http://localhost/health"));
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(client, "http://obcy.example/health"));
    }

    private static string Single(HttpResponseMessage response, string header) =>
        Assert.Single(response.Headers.TryGetValues(header, out var values) ? values : []);

    private static async Task<HttpStatusCode> StatusAsync(HttpClient client, string url)
    {
        using var response = await client.GetAsync(new Uri(url));
        return response.StatusCode;
    }
}