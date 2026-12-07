using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Tests.Accounts;

public sealed class OwnSessionTests
{
    private const string User = "u1";
    private const string Password = "Haslo1234!";

    private readonly FakeIdentity identity = new();
    private readonly FakeDirectory directory = new();
    private readonly FakeAccess access = new();
    private readonly FakeDatabase database = new();
    private readonly FakeSession session;

    public OwnSessionTests()
    {
        session = new FakeSession(identity);
        access.Roles.Add(RoleAccess.Create(BuiltInRoles.User, requiresTwoFactor: false, isScoped: false, []));
        identity.Add(User);
        directory.Add(User, BuiltInRoles.User);
    }

    private TwoFactorPolicy Policy => new(directory, access);

    private void AssertSessionSurvivedStampChange()
    {
        Assert.Equal(1, Math.Sign(identity.Stamps.GetValueOrDefault(User)));
        Assert.True(session.IsValidFor(User));
    }

    [Fact]
    public async Task PasswordChangeKeepsOwnSession()
    {
        Assert.True((await new ChangeAccountPassword(identity, session, Access.As(User)).ExecuteAsync(Password, "NoweHaslo123!")).Succeeded);
        AssertSessionSurvivedStampChange();
    }

    [Fact]
    public async Task EmailChangeKeepsOwnSession()
    {
        var emails = new AccountEmails(new FakeComposer(), database, new FakeTimeProvider());
        Assert.True(await new ConfirmAccountEmailChange(identity, session, emails).ExecuteAsync(User, "nowy@test.local", $"change-{User}-nowy@test.local"));
        AssertSessionSurvivedStampChange();
    }

    [Fact]
    public async Task TwoFactorChangesKeepOwnSession()
    {
        await new PrepareAuthenticator(identity, session, Policy, Access.As(User)).ExecuteAsync();
        AssertSessionSurvivedStampChange();

        Assert.True((await new EnableTwoFactor(identity, session, Access.As(User)).ExecuteAsync(FakeIdentity.ValidCode)).Verified);
        AssertSessionSurvivedStampChange();

        Assert.True((await new ResetTwoFactorKey(identity, session, Access.As(User)).ExecuteAsync(Password)).Succeeded);
        AssertSessionSurvivedStampChange();

        await new EnableTwoFactor(identity, session, Access.As(User)).ExecuteAsync(FakeIdentity.ValidCode);
        Assert.True((await new DisableTwoFactor(identity, Policy, session, Access.As(User)).ExecuteAsync(Password)).Succeeded);
        AssertSessionSurvivedStampChange();
    }
}
