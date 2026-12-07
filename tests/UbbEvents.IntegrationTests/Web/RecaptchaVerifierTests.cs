using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System.Net;
using UbbEvents.Web.Security.BotProtection;

namespace UbbEvents.IntegrationTests.Web;

public sealed class RecaptchaVerifierTests
{
    private static readonly RecaptchaOptions Configured = new() { SiteKey = "site", SecretKey = "secret" };

    private sealed class FakeGoogle(Func<HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(respond());
        }
    }

    private static FakeGoogle Answer(string json) =>
        new(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") });

    private static RecaptchaVerifier Verifier(FakeGoogle google, RecaptchaOptions options, string? publicUrl = "https://wydarzenia.test") =>
        new(
            new HttpClient(google),
            Options.Create(options),
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["App:PublicUrl"] = publicUrl }).Build(),
            NullLogger<RecaptchaVerifier>.Instance);

    [Fact]
    public async Task SolvedOnOwnSiteIsAccepted()
    {
        var google = Answer("""{ "success": true, "hostname": "wydarzenia.test" }""");

        Assert.True(await Verifier(google, Configured).VerifyAsync("token", "10.0.0.1"));
        Assert.Equal(1, google.Calls);
    }

    [Fact]
    public async Task SolvedOnOtherSiteIsRejected()
    {
        var google = Answer("""{ "success": true, "hostname": "evil.example" }""");

        Assert.False(await Verifier(google, Configured).VerifyAsync("token", null));
    }

    [Fact]
    public async Task FailedChallengeIsRejected()
    {
        var google = Answer("""{ "success": false, "error-codes": ["invalid-input-response"] }""");

        Assert.False(await Verifier(google, Configured).VerifyAsync("token", null));
    }

    [Fact]
    public async Task MissingTokenIsRejectedWithoutAskingGoogle()
    {
        var google = Answer("""{ "success": true }""");

        Assert.False(await Verifier(google, Configured).VerifyAsync("  ", null));
        Assert.Equal(0, google.Calls);
    }

    [Fact]
    public async Task MissingSecretRejectsEveryForm()
    {
        var google = Answer("""{ "success": true }""");

        Assert.False(await Verifier(google, new RecaptchaOptions { SiteKey = "site" }).VerifyAsync("token", null));
    }

    [Fact]
    public async Task UnavailableGoogleRejects()
    {
        var google = new FakeGoogle(() => throw new HttpRequestException("timeout"));

        Assert.False(await Verifier(google, Configured).VerifyAsync("token", null));
    }

    [Fact]
    public async Task DisabledCheckAcceptsWithoutAskingGoogle()
    {
        var google = Answer("""{ "success": false }""");

        Assert.True(await Verifier(google, new RecaptchaOptions { Enabled = false }).VerifyAsync(null, null));
        Assert.Equal(0, google.Calls);
    }
}