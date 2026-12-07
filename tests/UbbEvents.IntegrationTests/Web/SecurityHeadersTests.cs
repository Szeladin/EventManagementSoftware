using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;
using UbbEvents.Web.Security;

namespace UbbEvents.IntegrationTests.Web;

public sealed partial class SecurityHeadersTests
{
    [GeneratedRegex("'nonce-([0-9A-F]+)'")]
    private static partial Regex HeaderNonce();

    private static async Task<WebApplication> StartAsync(List<string> seen)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production });
        builder.WebHost.UseTestServer();
        var app = builder.Build();
        app.UseExceptionHandler("/error");
        app.UseStatusCodePagesWithReExecute("/not-found");
        app.UseSecurityHeaders();
        app.Use((context, next) =>
        {
            seen.Add(SecurityHeaders.Nonce(context));
            return next(context);
        });
        app.MapGet("/error", (HttpContext context) => SecurityHeaders.Nonce(context));
        app.MapGet("/not-found", (HttpContext context) => SecurityHeaders.Nonce(context));
        app.MapGet("/page", (HttpContext context) => SecurityHeaders.Nonce(context));
        app.MapGet("/broken", (Func<string>)(() => throw new InvalidOperationException("Test.")));
        app.MapGet("/missing", () => Results.NotFound());
        await app.StartAsync();
        return app;
    }

    [Theory]
    [InlineData("/page")]
    [InlineData("/missing")]
    [InlineData("/broken")]
    public async Task PageUsesTheNonceFromTheHeaderAlsoWhenShownAgain(string path)
    {
        var seen = new List<string>();
        await using var app = await StartAsync(seen);
        using var client = app.GetTestClient();

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative));
        var body = await response.Content.ReadAsStringAsync();
        var header = HeaderNonce().Match(Assert.Single(response.Headers.GetValues("Content-Security-Policy"))).Groups[1].Value;

        Assert.Equal(32, body.Length);
        Assert.Equal(body, header);
        Assert.All(seen, nonce => Assert.Equal(body, nonce));
        Assert.Equal(path == "/page" ? 1 : 2, seen.Count);
        Assert.Equal("SAMEORIGIN", Assert.Single(response.Headers.GetValues("X-Frame-Options")));
    }
}
