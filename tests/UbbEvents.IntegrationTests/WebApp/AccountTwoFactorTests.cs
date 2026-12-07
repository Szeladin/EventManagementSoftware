using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UbbEvents.Application.Accounts;
using UbbEvents.Domain.Accounts;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.WebApp;

[Collection(AppCollection.Name)]
public sealed partial class AccountTwoFactorTests(AppFactory factory)
{
    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryToken();

    private Task<ApplicationUser> CreateUserAsync() =>
        TestUsers.CreateAsync(factory.Services, "Ola", "Dwuskładnikowa", "Haslo-123456", confirmed: true);

    [SuppressMessage("Security", "CA5350", Justification = "Aplikacje uwierzytelniające liczą TOTP (RFC 6238) przez HMAC-SHA1.")]
    private static string Totp(string base32Key)
    {
        var bits = string.Concat(base32Key.ToUpperInvariant().Select(c => Convert.ToString("ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".IndexOf(c), 2).PadLeft(5, '0')));
        var key = Enumerable.Range(0, bits.Length / 8).Select(i => Convert.ToByte(bits.Substring(i * 8, 8), 2)).ToArray();
        var counter = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
        var hash = HMACSHA1.HashData(key, counter);
        var offset = hash[^1] & 0x0F;
        var value = (BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(offset)) & 0x7FFFFFFF) % 1_000_000;
        return value.ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    [LocalDbFact]
    public async Task AuthenticatorCodeFromKeyIsAcceptedAndRecoveryCodesCounted()
    {
        var user = await CreateUserAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetRequiredService<IAccountIdentity>();

        Assert.Equal(new AuthenticatorState(false, false, 0), await identity.AuthenticatorStateAsync(user.Id));
        await identity.ResetAuthenticatorKeyAsync(user.Id);
        var key = (await identity.GetAuthenticatorKeyAsync(user.Id))!;

        Assert.False(await identity.VerifyAuthenticatorCodeAsync(user.Id, "000000"));
        Assert.True(await identity.VerifyAuthenticatorCodeAsync(user.Id, Totp(key)));
        await identity.SetTwoFactorEnabledAsync(user.Id, true);
        var codes = await identity.CreateRecoveryCodesAsync(user.Id, EnableTwoFactor.RecoveryCodeCount);

        Assert.Equal(EnableTwoFactor.RecoveryCodeCount, codes.Count);
        Assert.Equal(new AuthenticatorState(true, true, EnableTwoFactor.RecoveryCodeCount), await identity.AuthenticatorStateAsync(user.Id));
    }

    [LocalDbFact]
    public async Task PersonWithPanelRoleCanSkipSetUpAndSeesTheNotice()
    {
        var user = await TestUsers.CreateAsync(
            factory.Services, "Ola", "Koordynująca", "Haslo-123456", confirmed: true, roles: [BuiltInRoles.User, BuiltInRoles.Coordinator]);
        var client = factory.ClientFor(new TestUser(user.Id, [BuiltInRoles.User, BuiltInRoles.Coordinator]));

        var home = await client.GetStringAsync("/Account/Manage");
        var setUp = await client.GetStringAsync("/Account/Manage/EnableAuthenticator?returnUrl=%2Freservations");
        var fromPanel = await client.GetStringAsync("/Account/Manage/EnableAuthenticator?returnUrl=%2Fadmin%2Foffers");
        var fromDenied = await client.GetStringAsync("/Account/Manage/EnableAuthenticator?returnUrl=%2FAccount%2FAccessDenied");

        Assert.Contains("id=\"panel-notice\"", home, StringComparison.Ordinal);
        Assert.Contains("href=\"Account/Manage/EnableAuthenticator\"", home, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"panel-notice\"", setUp, StringComparison.Ordinal);
        Assert.Contains("href=\"reservations\" id=\"skip-2fa\"", setUp, StringComparison.Ordinal);
        Assert.Contains("href=\"\" id=\"skip-2fa\"", fromPanel.Replace("href id", "href=\"\" id", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("href=\"\" id=\"skip-2fa\"", fromDenied.Replace("href id", "href=\"\" id", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    private async Task<HttpClient> SignedInAsync(ApplicationUser user)
    {
        var client = factory.ClientFor();
        var page = await client.GetStringAsync("/Account/Login");
        using var response = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = AntiforgeryToken().Match(page).Groups[1].Value,
            ["_handler"] = "login",
            ["Input.Email"] = user.Email!,
            ["Input.Password"] = "Haslo-123456",
        }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return client;
    }

    [LocalDbFact]
    public async Task SignedInPersonSeesTheNoticeRightAfterGettingTheRoleAndNoLongerAfterLosingIt()
    {
        var user = await TestUsers.CreateAsync(
            factory.Services, "Ola", "Awansująca", "Haslo-123456", confirmed: true, roles: [BuiltInRoles.User]);
        var client = await SignedInAsync(user);
        Assert.DoesNotContain("id=\"panel-notice\"", await client.GetStringAsync("/Account/Manage"), StringComparison.Ordinal);

        async Task SetRolesAsync(params string[] roles)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            using var actor = TestActors.AsAdmin();
            var result = await scope.ServiceProvider.GetRequiredService<SetAccountRoles>().ExecuteAsync(new SetAccountRolesInput(user.Id, roles));
            Assert.True(result.Succeeded);
        }

        await SetRolesAsync(BuiltInRoles.Coordinator);
        Assert.Contains("id=\"panel-notice\"", await client.GetStringAsync("/Account/Manage"), StringComparison.Ordinal);

        await SetRolesAsync();
        Assert.DoesNotContain("id=\"panel-notice\"", await client.GetStringAsync("/Account/Manage"), StringComparison.Ordinal);
        await using var db = await factory.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        var email = await db.OutgoingEmails.AsNoTracking().SingleAsync(e => e.To == user.Email);
        Assert.Contains("Rola: Koordynator.", email.TextBody, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task PersonWithoutPanelRoleSeesNoNoticeOrSkip()
    {
        var user = await CreateUserAsync();
        var client = factory.ClientFor(new TestUser(user.Id, [BuiltInRoles.User]));

        Assert.DoesNotContain("id=\"panel-notice\"", await client.GetStringAsync("/Account/Manage"), StringComparison.Ordinal);
        Assert.DoesNotContain("skip-2fa", await client.GetStringAsync("/Account/Manage/EnableAuthenticator"), StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"panel-notice\"", await factory.ClientFor().GetStringAsync("/"), StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task TwoFactorPagesRenderOrRedirect()
    {
        var user = await CreateUserAsync();
        var client = factory.ClientFor(new TestUser(user.Id, [BuiltInRoles.User]));

        using var overview = await client.GetAsync("/Account/Manage/TwoFactorAuthentication");
        using var enable = await client.GetAsync("/Account/Manage/EnableAuthenticator");
        using var reset = await client.GetAsync("/Account/Manage/ResetAuthenticator");
        using var disable = await client.GetAsync("/Account/Manage/Disable2fa");
        using var codes = await client.GetAsync("/Account/Manage/GenerateRecoveryCodes");

        Assert.All([overview, enable, reset], response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Contains("otpauth://totp/", WebUtility.HtmlDecode(await enable.Content.ReadAsStringAsync()), StringComparison.Ordinal);
        Assert.All([disable, codes], response => Assert.EndsWith(
            "/Account/Manage/TwoFactorAuthentication", response.Headers.Location?.OriginalString, StringComparison.Ordinal));
    }
}