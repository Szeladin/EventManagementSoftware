using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using UbbEvents.Application.Accounts;
using UbbEvents.Domain.Accounts;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.WebApp;

[Collection(AppCollection.Name)]
public sealed partial class AccountPasswordTests(AppFactory factory)
{
    private const string OldPassword = "Stare-haslo-123";

    [GeneratedRegex(@"Account/ResetPassword\?userId=[a-f0-9\-]+&code=([A-Za-z0-9_\-]+)")]
    private static partial Regex ResetLink();

    private Task<ApplicationUser> CreateUserAsync() =>
        TestUsers.CreateAsync(factory.Services, "Ola", "Resetująca", OldPassword, confirmed: true);

    [LocalDbFact]
    public async Task ResetLinkFromQueuedEmailSetsNewPassword()
    {
        var user = await CreateUserAsync();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<RequestPasswordReset>().ExecuteAsync(user.Email!);
        }

        string body;
        await using (var db = await factory.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync())
        {
            body = (await db.OutgoingEmails.AsNoTracking().SingleAsync(e => e.To == user.Email)).TextBody;
        }

        var code = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(ResetLink().Match(body).Groups[1].Value));
        var link = "/" + ResetLink().Match(body).Value;
        var guest = factory.ClientFor();
        using (var form = await guest.GetAsync(link))
        {
            Assert.Equal(HttpStatusCode.OK, form.StatusCode);
            Assert.DoesNotContain("Input.Email", await form.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        await using var reset = factory.Services.CreateAsyncScope();
        var result = await reset.ServiceProvider.GetRequiredService<ResetAccountPassword>().ExecuteAsync(user.Id, code, "Nowe-haslo-456");

        Assert.True(result.Succeeded);
        var users = reset.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True(await users.CheckPasswordAsync((await users.FindByIdAsync(user.Id))!, "Nowe-haslo-456"));
        using var used = await guest.GetAsync(link);
        Assert.EndsWith("/Account/InvalidPasswordReset", used.Headers.Location?.OriginalString, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task ProfileAndPasswordPagesRender()
    {
        var user = await CreateUserAsync();
        var client = factory.ClientFor(new TestUser(user.Id, [BuiltInRoles.User]));

        using var profile = await client.GetAsync("/Account/Manage");
        using var change = await client.GetAsync("/Account/Manage/ChangePassword");
        using var forgot = await factory.ClientFor().GetAsync("/Account/ForgotPassword");
        using var reset = await factory.ClientFor().GetAsync("/Account/InvalidPasswordReset");

        Assert.Contains("Resetująca", WebUtility.HtmlDecode(await profile.Content.ReadAsStringAsync()), StringComparison.Ordinal);
        Assert.All([profile, change, forgot, reset], response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
    }

    [LocalDbFact]
    public async Task BrokenResetLinkLeadsToItsPage()
    {
        foreach (var query in new[] { "", "?userId=u9&code=YWJj", "?userId=u9&code=a" })
        {
            using var response = await factory.ClientFor().GetAsync("/Account/ResetPassword" + query);

            Assert.EndsWith("/Account/InvalidPasswordReset", response.Headers.Location?.OriginalString, StringComparison.Ordinal);
        }
    }

    [LocalDbFact]
    public async Task SignedInPersonIsSentFromGuestPagesToTheProfile()
    {
        var user = await CreateUserAsync();
        foreach (var page in new[] { "Login?ReturnUrl=%2Fadmin", "Register", "ForgotPassword", "ResendEmailConfirmation" })
        {
            using var response = await factory.ClientFor(new TestUser(user.Id, [BuiltInRoles.User])).GetAsync("/Account/" + page);
            using var guest = await factory.ClientFor().GetAsync("/Account/" + page);

            Assert.EndsWith("/Account/Manage", response.Headers.Location?.OriginalString, StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.OK, guest.StatusCode);
        }
    }

    [LocalDbFact]
    public async Task WrongCurrentPasswordAndTooShortPasswordGiveIdentityCodes()
    {
        var user = await CreateUserAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetRequiredService<IAccountIdentity>();

        var wrong = await identity.ChangePasswordAsync(user.Id, "zle-haslo-000", "Nowe-haslo-456");
        var tooShort = await identity.ChangePasswordAsync(user.Id, OldPassword, "krotkie");

        Assert.Contains(nameof(IdentityErrorDescriber.PasswordMismatch), wrong.Errors);
        Assert.Contains(nameof(IdentityErrorDescriber.PasswordTooShort), tooShort.Errors);
    }
}