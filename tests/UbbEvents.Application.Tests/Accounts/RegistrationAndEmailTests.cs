using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Privacy;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Privacy;

namespace UbbEvents.Application.Tests.Accounts;

public sealed class RegistrationAndEmailTests
{
    private static readonly DateOnly Day = new(2030, 5, 1);

    private readonly FakeTimeProvider time = new(new DateTimeOffset(2030, 6, 1, 10, 0, 0, TimeSpan.Zero));
    private readonly FakeIdentity identity = new();
    private readonly FakeSession session = new();
    private readonly FakeDatabase database = new();
    private readonly Clauses clauses = new();

    private sealed class Clauses : IPrivacyClauses
    {
        public List<PrivacyClauseVersion> Versions { get; } = [];

        public Task<IReadOnlyList<PrivacyClauseVersion>> ListVersionsAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PrivacyClauseVersion>>(Versions);
    }

    private AccountEmails Emails => new(new FakeComposer(), database, time);

    private Task<AccountResult> RegisterAsync(string email = "nowa@test.local", string password = "Haslo-12345") =>
        new RegisterAccount(identity, clauses, new FakeLinks(), Emails, time)
            .ExecuteAsync(new RegistrationInput(" Ewa ", "Nowa", email, password, Language.En));

    [Fact]
    public async Task NewAccountGetsUserRoleConsentAndConfirmationEmail()
    {
        clauses.Versions.Add(PrivacyClauseVersion.Create(1, "Klauzula", null, Day, Day, null, DateTimeOffset.MinValue));

        var result = await RegisterAsync();

        Assert.True(result.Succeeded);
        var account = Assert.Single(identity.Accounts.Values);
        Assert.Equal(("Ewa", Language.En, false), (account.FirstName, account.Language, account.EmailConfirmed));
        var (userId, role, consent) = identity.Registered!.Value;
        Assert.Equal((account.Id, BuiltInRoles.User), (userId, role));
        Assert.Equal((account.Id, ConsentContext.Registration), (consent!.UserId, consent.Context));
        var email = identity.Confirmation!;
        Assert.Equal(("nowa@test.local", EmailKinds.Confirm), (email.To, email.Subject));
        Assert.Empty(database.Emails.Queued);
        Assert.Contains($"code=confirm-{account.Id}", email.HtmlBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutClauseThereIsNoConsent()
    {
        await RegisterAsync();

        Assert.Null(identity.Registered!.Value.Consent);
    }

    [Fact]
    public async Task TakenAddressLooksSuccessfulAndSendsNothing()
    {
        identity.Add("u1");

        var result = await RegisterAsync(email: "U1@test.local");

        Assert.True(result.Succeeded);
        Assert.Null(identity.Registered);
        Assert.Null(identity.Confirmation);
        Assert.Empty(database.Emails.Queued);
    }

    [Fact]
    public async Task RejectedPasswordGivesIdentityCodes()
    {
        var result = await RegisterAsync(password: "krotkie");

        Assert.Equal(["PasswordTooShort"], result.Errors);
        Assert.Empty(identity.Accounts);
    }

    [Fact]
    public async Task FailedRegistrationSendsNoEmail()
    {
        identity.NextRegistrationFailure = AccountResult.Fail(AppErrors.RegistrationFailed);

        var result = await RegisterAsync();

        Assert.Equal([AppErrors.RegistrationFailed], result.Errors);
        Assert.Empty(identity.Accounts);
        Assert.Null(identity.Confirmation);
        Assert.Empty(database.Emails.Queued);
    }

    [Fact]
    public async Task ConfirmationLinkConfirmsOnlyWithItsToken()
    {
        identity.Add("u1", emailConfirmed: false);
        var confirm = new ConfirmAccountEmail(identity);

        Assert.False(await confirm.ExecuteAsync("u1", "obcy"));
        Assert.False(await confirm.ExecuteAsync("nieznane", "confirm-nieznane"));
        Assert.True(await confirm.ExecuteAsync("u1", "confirm-u1"));
        Assert.True(identity.Accounts["u1"].EmailConfirmed);
    }

    [Fact]
    public async Task ConfirmationIsResentOnlyForUnconfirmedAddress()
    {
        identity.Add("u1", emailConfirmed: false);
        identity.Add("u2");
        var send = new SendEmailConfirmation(identity, new FakeLinks(), Emails);

        await send.ExecuteAsync("u1@test.local");
        await send.ExecuteAsync("u2@test.local");
        await send.ExecuteAsync("nikt@test.local");

        Assert.Equal("u1@test.local", Assert.Single(database.Emails.Queued).To);
    }

    [Fact]
    public async Task EmailChangeLinkGoesToNewAddressUnlessTaken()
    {
        identity.Add("u1");
        identity.Add("u2");
        var request = new RequestEmailChange(identity, new FakeLinks(), Emails, Access.As("u1"));

        Assert.Equal(EmailChangeRequest.IncorrectPassword, await request.ExecuteAsync("inny@test.local", "zle"));
        Assert.Equal(EmailChangeRequest.Unchanged, await request.ExecuteAsync(" U1@test.local ", "Haslo1234!"));
        Assert.Equal(EmailChangeRequest.LinkSent, await request.ExecuteAsync("u2@test.local", "Haslo1234!"));
        Assert.Equal(EmailChangeRequest.LinkSent, await request.ExecuteAsync("nowy@test.local", "Haslo1234!"));

        var email = Assert.Single(database.Emails.Queued);
        Assert.Equal("nowy@test.local", email.To);
        Assert.Contains("code=change-u1-nowy@test.local", email.HtmlBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConfirmedEmailChangeRefreshesSessionAndTellsOldAddress()
    {
        identity.Add("u1");
        var confirm = new ConfirmAccountEmailChange(identity, session, Emails);

        Assert.False(await confirm.ExecuteAsync("u1", "nowy@test.local", "obcy"));
        Assert.Empty(database.Emails.Queued);
        Assert.True(await confirm.ExecuteAsync("u1", "nowy@test.local", "change-u1-nowy@test.local"));

        Assert.Equal("nowy@test.local", identity.Accounts["u1"].Email);
        Assert.Equal(["u1"], session.Refreshed);
        var email = Assert.Single(database.Emails.Queued);
        Assert.Equal(("u1@test.local", EmailKinds.EmailChanged, ""), (email.To, email.Subject, email.HtmlBody));
    }
}
