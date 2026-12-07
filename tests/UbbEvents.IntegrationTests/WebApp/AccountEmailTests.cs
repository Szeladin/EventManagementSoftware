using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Notifications;
using UbbEvents.Domain.Accounts;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.WebApp;

[Collection(AppCollection.Name)]
public sealed partial class AccountEmailTests(AppFactory factory)
{
    [GeneratedRegex(@"Account/ConfirmEmail\?userId=([^&\s]+)&code=([A-Za-z0-9_\-]+)")]
    private static partial Regex ConfirmLink();

    private async Task<string> QueuedTextAsync(string to)
    {
        await using var db = await factory.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        return (await db.OutgoingEmails.AsNoTracking().SingleAsync(e => e.To == to)).TextBody;
    }

    [LocalDbFact]
    public async Task RegisteredAccountConfirmsWithLinkFromQueuedEmail()
    {
        var email = $"{Guid.NewGuid():N}@test.local";
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var result = await scope.ServiceProvider.GetRequiredService<RegisterAccount>()
                .ExecuteAsync(new RegistrationInput("Ewa", "Rejestrująca", email, "Haslo-123456", Language.Pl));
            Assert.True(result.Succeeded);
        }

        var match = ConfirmLink().Match(await QueuedTextAsync(email));
        var code = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(match.Groups[2].Value));
        await using var confirm = factory.Services.CreateAsyncScope();
        Assert.True(await confirm.ServiceProvider.GetRequiredService<ConfirmAccountEmail>().ExecuteAsync(match.Groups[1].Value, code));

        var users = confirm.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByEmailAsync(email))!;
        Assert.True(user.EmailConfirmed);
        Assert.Equal([BuiltInRoles.User], await users.GetRolesAsync(user));
    }

    [LocalDbFact]
    public async Task EmailChangeLinkChangesTheAddressWithoutSigningIn()
    {
        var user = await TestUsers.CreateAsync(factory.Services, "Ola", "Zmieniająca", "Haslo-123456", confirmed: true);
        var email = TestUsers.NewEmail();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var token = await users.GenerateChangeEmailTokenAsync((await users.FindByIdAsync(user.Id))!, email);
            var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

            using var response = await factory.ClientFor().GetAsync(
                $"/Account/ConfirmEmailChange?userId={user.Id}&email={Uri.EscapeDataString(email)}&code={code}");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var cookies = response.Headers.TryGetValues("Set-Cookie", out var values) ? values.ToList() : [];
            Assert.DoesNotContain(cookies, c => c.Contains("Identity.Application", StringComparison.Ordinal) || c.Contains("UbbEvents.Login", StringComparison.Ordinal));
        }

        await using var check = factory.Services.CreateAsyncScope();
        Assert.Equal(email, (await check.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(user.Id))!.Email);
    }

    [LocalDbFact]
    public async Task RegistrationAndEmailPagesRender()
    {
        var user = await TestUsers.CreateAsync(factory.Services, "Ola", "Mejlowa", "Haslo-123456", confirmed: true);

        var guest = factory.ClientFor();
        using var register = await guest.GetAsync("/Account/Register");
        using var resend = await guest.GetAsync("/Account/ResendEmailConfirmation");
        using var confirm = await guest.GetAsync("/Account/ConfirmEmail?userId=nieznane&code=YWJj");
        using var change = await guest.GetAsync("/Account/ConfirmEmailChange?userId=nieznane&email=a%40b.pl&code=YWJj");
        using var manage = await factory.ClientFor(new TestUser(user.Id, [BuiltInRoles.User])).GetAsync("/Account/Manage/Email");

        Assert.All([register, resend, confirm, change, manage], response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        var registerPage = WebUtility.HtmlDecode(await register.Content.ReadAsStringAsync());
        Assert.Contains("id=\"char-count\"", registerPage, StringComparison.Ordinal);
        Assert.Contains("data-text=\"Pozostało znaków: {0}\"", registerPage, StringComparison.Ordinal);
        Assert.Contains($"maxlength=\"{Account.NameMaxLength}\"", registerPage, StringComparison.Ordinal);
        Assert.Contains(user.Email!, WebUtility.HtmlDecode(await manage.Content.ReadAsStringAsync()), StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task TakenAddressComesBackAsOneApplicationCode()
    {
        var email = $"{Guid.NewGuid():N}@test.local";
        await using var scope = factory.Services.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetRequiredService<IAccountIdentity>();
        Task<EmailMessage> Confirmation(string token) => Task.FromResult(new EmailMessage(email, null, "Potwierdzenie", token, token));
        Account NewAccount() => Account.Register(Guid.NewGuid().ToString(), "Ewa", "Zajęta", Language.Pl, TestClock.Now);

        Assert.True((await identity.RegisterAsync(NewAccount(), email, "Haslo-123456", BuiltInRoles.User, null, Confirmation)).Succeeded);
        Assert.Equal([AppErrors.EmailTaken], (await identity.RegisterAsync(NewAccount(), email, "Haslo-123456", BuiltInRoles.User, null, Confirmation)).Errors);
    }
}
