using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Tests.Accounts;

public sealed class ProfileAndPasswordTests
{
    private readonly FakeIdentity identity = new();
    private readonly FakeSession session = new();
    private readonly FakeDatabase database = new();

    private Task RequestResetAsync(string email) =>
        new RequestPasswordReset(identity, new FakeLinks(), new AccountEmails(new FakeComposer(), database, new FakeTimeProvider())).ExecuteAsync(email);

    private Task<Result> UpdateProfileAsync(ProfileInput input) =>
        new UpdateProfile(database, session, Access.As("u1")).ExecuteAsync(input);

    [Fact]
    public async Task ProfileIsSavedTrimmedAndSessionRefreshed()
    {
        database.Accounts.Add("u1");

        var result = await UpdateProfileAsync(new ProfileInput(" Ewa ", " Kowal ", Language.En));

        Assert.True(result.Succeeded);
        var saved = database.Accounts.Stored["u1"];
        Assert.Equal(("Ewa", "Kowal", Language.En), (saved.FirstName, saved.LastName, saved.Language));
        Assert.Equal(1, database.Saves);
        Assert.Equal(["u1"], session.Refreshed);
    }

    [Fact]
    public async Task FailedSaveDoesNotRefreshSession()
    {
        database.Accounts.Add("u1");
        database.NextSave = Result.Fail(AppErrors.Concurrency);

        var result = await UpdateProfileAsync(new ProfileInput("Ewa", "Kowal", Language.Pl));

        Assert.Equal(AppErrors.Concurrency, result.Error);
        Assert.Empty(session.Refreshed);
    }

    [Fact]
    public async Task MissingAccountIsNotFound()
    {
        var result = await UpdateProfileAsync(new ProfileInput("Ewa", "Kowal", Language.Pl));

        Assert.Equal(AppErrors.NotFound, result.Error);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task ChosenLanguageIsSavedOnOwnAccount()
    {
        database.Accounts.Add("u1");

        await new SetAccountLanguage(database, Access.As("u1")).ExecuteAsync(Language.En);

        Assert.Equal(Language.En, database.Accounts.Stored["u1"].Language);
        Assert.Equal(1, database.Saves);
    }

    [Fact]
    public async Task SameLanguageIsNotSavedAgain()
    {
        database.Accounts.Add("u1");

        await new SetAccountLanguage(database, Access.As("u1")).ExecuteAsync(Language.Pl);

        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task EmptyNameIsRejectedWithoutSaving()
    {
        database.Accounts.Add("u1");

        var result = await UpdateProfileAsync(new ProfileInput("  ", "Kowal", Language.Pl));

        Assert.Equal(DomainErrors.NameRequired, result.Error);
        Assert.Equal("Anna", database.Accounts.Stored["u1"].FirstName);
        Assert.Equal(0, database.Saves);
        Assert.Empty(session.Refreshed);
    }

    [Fact]
    public async Task PasswordChangeRefreshesSessionOnlyOnSuccess()
    {
        identity.Add("u1", password: "Stare1234!");
        var change = new ChangeAccountPassword(identity, session, Access.As("u1"));

        var wrong = await change.ExecuteAsync("zle-haslo", "Nowe1234!");
        var right = await change.ExecuteAsync("Stare1234!", "Nowe1234!");

        Assert.Equal(["PasswordMismatch"], wrong.Errors);
        Assert.True(right.Succeeded);
        Assert.Equal(["u1"], session.OthersEnded);
    }

    [Fact]
    public async Task ResetLinkIsQueuedForConfirmedAddress()
    {
        identity.Add("u1");

        await RequestResetAsync("U1@test.local");

        var email = Assert.Single(database.Emails.Queued);
        Assert.Equal(("u1@test.local", EmailKinds.Reset), (email.To, email.Subject));
        Assert.Contains("code=token-u1", email.HtmlBody, StringComparison.Ordinal);
        Assert.Equal(1, database.Saves);
    }

    [Theory]
    [InlineData("u1@test.local")]
    [InlineData("nieznany@test.local")]
    public async Task UnconfirmedOrUnknownAddressGetsNoEmail(string email)
    {
        identity.Add("u1", emailConfirmed: false);

        await RequestResetAsync(email);

        Assert.Empty(database.Emails.Queued);
        Assert.Empty(identity.IssuedTokens);
    }

    [Fact]
    public async Task ResetSetsNewPasswordOfTheAccountFromTheLink()
    {
        identity.Add("u1");
        var changes = new FakeChanges();
        var reset = new ResetAccountPassword(identity, changes);

        var badToken = await reset.ExecuteAsync("u1", "obcy", "Inne1234!");
        var unknown = await reset.ExecuteAsync("u9", "token-u9", "Nowe1234!");
        Assert.Empty(changes.Users);
        var known = await reset.ExecuteAsync("u1", "token-u1", "Nowe1234!");

        Assert.Equal([("u1", true)], changes.Users);
        Assert.Equal(["InvalidToken"], badToken.Errors);
        Assert.False(unknown.Succeeded);
        Assert.True(known.Succeeded);
        Assert.Equal("Nowe1234!", identity.Passwords["u1"]);
    }

    [Fact]
    public async Task ResetLinkIsCheckedBeforeTheFormIsShown()
    {
        identity.Add("u1");
        var reset = new ResetAccountPassword(identity, new FakeChanges());

        Assert.True(await reset.IsLinkValidAsync("u1", "token-u1"));
        Assert.False(await reset.IsLinkValidAsync("u1", "obcy"));
        Assert.False(await reset.IsLinkValidAsync("u9", "token-u9"));
    }

    [Fact]
    public async Task OtherSessionsEndAndThisOneStays()
    {
        identity.Add("u1");
        var own = new FakeSession(identity);

        await new SignOutOtherSessions(identity, own, Access.As("u1")).ExecuteAsync();

        Assert.Equal(["u1"], identity.Revoked);
        Assert.True(own.IsValidFor("u1"));
        Assert.Equal(["u1"], own.OthersEnded);
    }
}
