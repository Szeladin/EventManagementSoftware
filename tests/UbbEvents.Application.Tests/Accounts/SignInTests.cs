using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Audit;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Tests.Accounts;

public sealed class SignInTests
{
    private static readonly DateTimeOffset Now = new(2030, 6, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeIdentity identity = new();
    private readonly FakeDirectory directory = new();
    private readonly FakeAccess access = new();
    private readonly FakeSession session;
    private readonly FakeDatabase database = new();
    private readonly FakeHumanVerification human = new();

    public SignInTests()
    {
        session = new FakeSession(identity);
        access.Roles.Add(RoleAccess.Create(BuiltInRoles.Admin, requiresTwoFactor: true, isScoped: false, []));
        access.Roles.Add(RoleAccess.Create(BuiltInRoles.User, requiresTwoFactor: false, isScoped: false, []));
    }

    private SignInJournal Journal => new(database, new FakeTimeProvider(Now));

    private void AddAccount(string id, bool twoFactor = true, bool blocked = false, params string[] roles)
    {
        identity.Add(id, password: "Haslo-123456");
        database.Accounts.Add(id);
        directory.Add(id, [BuiltInRoles.User, .. roles]);
        directory.Accounts[id] = directory.Accounts[id] with { TwoFactorEnabled = twoFactor, IsBlocked = blocked };
    }

    private Task<LoginResult> PasswordAsync(string email, string password = "Haslo-123456") =>
        new SignInWithPassword(identity, directory, session, Journal, new TwoFactorPolicy(directory, access), human)
            .ExecuteAsync(email, password, remember: false);

    [Fact]
    public async Task SuccessfulLoginIsRecordedWithAuthorAndDate()
    {
        AddAccount("u1");

        Assert.Equal(LoginResult.SignedIn, await PasswordAsync("u1@test.local"));

        Assert.Equal(Now, database.Accounts.Stored["u1"].LastLoginAt);
        Assert.Equal(1, database.Saves);
        var entry = Assert.Single(database.AuditLog.Entries);
        Assert.Equal((AuditAction.Login, "u1", "u1"), (entry.Action, entry.UserId, entry.EntityId));
    }

    [Fact]
    public async Task AdminWithoutTwoFactorMustSetItUp()
    {
        AddAccount("admin", twoFactor: false, roles: BuiltInRoles.Admin);

        Assert.Equal(LoginResult.MustSetUpTwoFactor, await PasswordAsync("admin@test.local"));
    }

    [Fact]
    public async Task UnknownAddressFailsWithoutAnyRecord()
    {
        Assert.Equal(LoginResult.Failed, await PasswordAsync("nikt@test.local"));
        Assert.Empty(database.AuditLog.Entries);
    }

    [Fact]
    public async Task WrongPasswordIsRecordedWithoutAuthor()
    {
        AddAccount("u1");
        session.NextStatus = SignInStatus.Failed;

        Assert.Equal(LoginResult.Failed, await PasswordAsync("u1@test.local", "zle"));

        var entry = Assert.Single(database.AuditLog.Entries);
        Assert.Equal((AuditAction.LoginFailed, null, "u1"), (entry.Action, entry.UserId, entry.EntityId));
        Assert.Contains(entry.Changes!, c => c.After == "WrongCredentials");
    }

    [Fact]
    public async Task BlockedAccountIsToldOnlyAfterCorrectPassword()
    {
        AddAccount("u1", blocked: true);
        session.NextStatus = SignInStatus.NotAllowed;

        Assert.Equal(LoginResult.Blocked, await PasswordAsync("u1@test.local"));
        Assert.Equal(LoginResult.Failed, await PasswordAsync("u1@test.local", "zle"));
        Assert.Equal(["u1@test.local"], human.Failures);
    }

    [Fact]
    public async Task UnconfirmedAddressAndLockoutAreRecognised()
    {
        AddAccount("u1");
        session.NextStatus = SignInStatus.NotAllowed;
        Assert.Equal(LoginResult.EmailNotConfirmed, await PasswordAsync("u1@test.local"));

        identity.LockedOut.Add("u1");
        Assert.Equal(LoginResult.LockedOut, await PasswordAsync("u1@test.local"));
    }

    [Fact]
    public async Task CaptchaIsRequiredAlikeForExistingAndUnknownAddress()
    {
        AddAccount("u1");
        human.RequiredFor.UnionWith(["u1@test.local", "nikt@test.local"]);

        Assert.Equal(LoginResult.CaptchaRequired, await PasswordAsync("u1@test.local"));
        Assert.Equal(LoginResult.CaptchaRequired, await PasswordAsync("nikt@test.local"));
        Assert.Null(database.Accounts.Stored["u1"].LastLoginAt);

        human.Passed = true;
        Assert.Equal(LoginResult.SignedIn, await PasswordAsync("u1@test.local"));
        Assert.Empty(human.Failures);
    }

    [Fact]
    public async Task FailedAttemptsAreCountedEvenWithoutAccount()
    {
        AddAccount("u1");

        Assert.Equal(LoginResult.SignedIn, await PasswordAsync("u1@test.local"));
        Assert.Equal(LoginResult.Failed, await PasswordAsync("nikt@test.local"));
        session.NextStatus = SignInStatus.Failed;
        Assert.Equal(LoginResult.Failed, await PasswordAsync("u1@test.local", "zle"));
        session.NextStatus = SignInStatus.NotAllowed;
        Assert.Equal(LoginResult.EmailNotConfirmed, await PasswordAsync("u1@test.local"));

        Assert.Equal(["nikt@test.local", "u1@test.local"], human.Failures);
    }

    private SignInWithSecondFactor Second => new(
        session, Journal, identity, new AccountEmails(new FakeComposer(), database, new FakeTimeProvider(Now)), new FakeLinks());

    [Fact]
    public async Task LockedPlaceIsRefusedBeforeThePasswordIsChecked()
    {
        AddAccount("u1");
        human.Locked.Add("u1@test.local");

        Assert.Equal(LoginResult.LockedOut, await PasswordAsync("u1@test.local"));
        Assert.Empty(database.AuditLog.Entries);
        Assert.Empty(human.Failures);
    }

    [Fact]
    public async Task FailureThatLocksThePlaceIsToldAtOnceAlsoForUnknownAddress()
    {
        human.LockAfter = 2;

        Assert.Equal(LoginResult.Failed, await PasswordAsync("nikt@test.local"));
        Assert.Equal(LoginResult.LockedOut, await PasswordAsync("nikt@test.local"));
    }

    [Fact]
    public async Task CorrectPasswordClearsTheFailuresOfThePlace()
    {
        AddAccount("u1");
        await PasswordAsync("u1@test.local");
        session.NextStatus = SignInStatus.RequiresTwoFactor;
        await PasswordAsync("u1@test.local");
        session.NextStatus = SignInStatus.Failed;
        await PasswordAsync("u1@test.local", "zle");

        Assert.Equal(["u1@test.local", "u1@test.local"], human.Successes);
    }

    [Fact]
    public async Task OwnerIsAskedOnceWhenWrongCodesLockTheAccount()
    {
        AddAccount("u1");
        session.Pending = "u1";
        session.NextStatus = SignInStatus.Failed;
        Assert.Equal(LoginResult.Failed, await Second.ExecuteAsync(SecondFactor.Authenticator, "000000", false));
        Assert.Empty(database.Emails.Queued);

        session.LockOnAttempt = true;
        Assert.Equal(LoginResult.LockedOut, await Second.ExecuteAsync(SecondFactor.Authenticator, "000000", false));
        session.NextStatus = SignInStatus.LockedOut;
        Assert.Equal(LoginResult.LockedOut, await Second.ExecuteAsync(SecondFactor.Authenticator, "000000", false));

        var email = Assert.Single(database.Emails.Queued);
        Assert.Equal(("u1@test.local", EmailKinds.TwoFactorFailed, "https://test/forgot"), (email.To, email.Subject, email.HtmlBody));
    }

    [Fact]
    public async Task SecondFactorNeedsPendingLoginAndIsRecordedByMethod()
    {
        var second = Second;
        Assert.Equal(LoginResult.NoPendingLogin, await second.ExecuteAsync(SecondFactor.Authenticator, "123456", false));

        AddAccount("u1");
        session.Pending = "u1";
        Assert.Equal(LoginResult.SignedIn, await second.ExecuteAsync(SecondFactor.Authenticator, "123 456", false));
        session.NextStatus = SignInStatus.Failed;
        Assert.Equal(LoginResult.Failed, await second.ExecuteAsync(SecondFactor.RecoveryCode, "ab cd", false));

        Assert.Equal([("Authenticator", "123456"), ("RecoveryCode", "abcd")], session.Attempts);
        Assert.Equal([AuditAction.Login, AuditAction.LoginFailed], database.AuditLog.Entries.Select(e => e.Action));
        Assert.Contains(database.AuditLog.Entries[1].Changes!, c => c.After == "RecoveryCode");
    }
}
