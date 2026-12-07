using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Tests.Accounts;

public sealed class TwoFactorTests
{
    private readonly FakeIdentity identity = new();
    private readonly FakeDirectory directory = new();
    private readonly FakeAccess access = new();
    private readonly FakeSession session = new();

    public TwoFactorTests()
    {
        access.Roles.Add(RoleAccess.Create(BuiltInRoles.Admin, requiresTwoFactor: true, isScoped: false, []));
        access.Roles.Add(RoleAccess.Create(BuiltInRoles.User, requiresTwoFactor: false, isScoped: false, []));
    }

    private const string Password = "Haslo1234!";

    private TwoFactorPolicy Policy => new(directory, access);

    private void AddAccount(string id, params string[] roles)
    {
        identity.Add(id);
        directory.Add(id, [BuiltInRoles.User, .. roles]);
    }

    [Fact]
    public async Task KeyIsCreatedOnceAndSessionRefreshed()
    {
        AddAccount("u1");
        var prepare = new PrepareAuthenticator(identity, session, Policy, Access.As("u1"));

        var first = await prepare.ExecuteAsync();
        var second = await prepare.ExecuteAsync();

        Assert.Equal(("KEY1", "u1@test.local"), (first!.Key, first.Email));
        Assert.Equal("KEY1", second!.Key);
        Assert.Equal(["u1"], session.Refreshed);
    }

    [Fact]
    public async Task KeyIsNotShownAgainWhileTwoFactorIsEnabled()
    {
        AddAccount("u1");
        var prepare = new PrepareAuthenticator(identity, session, Policy, Access.As("u1"));
        await prepare.ExecuteAsync();
        await identity.SetTwoFactorEnabledAsync("u1", true);

        var setup = await prepare.ExecuteAsync();

        Assert.True(setup!.AlreadyEnabled);
        Assert.Equal(string.Empty, setup.Key);
    }

    [Fact]
    public async Task SetupSaysWhenRoleRequiresTwoFactor()
    {
        AddAccount("admin", BuiltInRoles.Admin);

        var setup = await new PrepareAuthenticator(identity, session, Policy, Access.As("admin")).ExecuteAsync();

        Assert.True(setup!.RequiredForRole);
    }

    [Fact]
    public async Task ValidCodeEnablesTwoFactorAndGivesCodesOnce()
    {
        AddAccount("u1");
        var enable = new EnableTwoFactor(identity, session, Access.As("u1"));

        var wrong = await enable.ExecuteAsync("000000");
        var first = await enable.ExecuteAsync("123 456");
        var again = await enable.ExecuteAsync("123-456");

        Assert.False(wrong.Verified);
        Assert.Equal(EnableTwoFactor.RecoveryCodeCount, first.RecoveryCodes!.Count);
        Assert.True(again.Verified);
        Assert.Null(again.RecoveryCodes);
        Assert.True(identity.TwoFactor["u1"].Enabled);
        Assert.Equal(["u1", "u1"], session.TwoFactorMarked);
    }

    [Fact]
    public async Task EnablingAgainGivesNewCodes()
    {
        AddAccount("u1");
        var enable = new EnableTwoFactor(identity, session, Access.As("u1"));
        await enable.ExecuteAsync("123456");
        await identity.SetTwoFactorEnabledAsync("u1", false);

        var again = await enable.ExecuteAsync("123456");

        Assert.Equal(EnableTwoFactor.RecoveryCodeCount, again.RecoveryCodes!.Count);
    }

    [Fact]
    public async Task RoleRequiringTwoFactorCannotDisableIt()
    {
        AddAccount("admin", BuiltInRoles.Admin);
        AddAccount("u1");
        await identity.SetTwoFactorEnabledAsync("admin", true);
        await identity.SetTwoFactorEnabledAsync("u1", true);

        Assert.Equal(AppErrors.TwoFactorRequired, (await Disable("admin").ExecuteAsync(Password)).Error);
        Assert.True((await Disable("u1").ExecuteAsync(Password)).Succeeded);
        Assert.Equal((true, false), (identity.TwoFactor["admin"].Enabled, identity.TwoFactor["u1"].Enabled));
        Assert.Equal(["u1"], session.Refreshed);
    }

    private DisableTwoFactor Disable(string userId) => new(identity, Policy, session, Access.As(userId));

    [Fact]
    public async Task SensitiveTwoFactorChangesNeedPassword()
    {
        AddAccount("u1");
        await identity.SetTwoFactorEnabledAsync("u1", true);

        Assert.Equal(AppErrors.IncorrectPassword, (await Disable("u1").ExecuteAsync("zle")).Error);
        Assert.Equal(AppErrors.IncorrectPassword, (await new ResetTwoFactorKey(identity, session, Access.As("u1")).ExecuteAsync("zle")).Error);
        Assert.Equal(AppErrors.IncorrectPassword, (await new CreateRecoveryCodes(identity, Access.As("u1")).ExecuteAsync("zle")).Error);
        Assert.True(identity.TwoFactor["u1"].Enabled);
        Assert.Empty(session.Refreshed);
    }

    [Fact]
    public async Task ResetGivesNewKeyAndTurnsTwoFactorOff()
    {
        AddAccount("u1");
        await identity.ResetAuthenticatorKeyAsync("u1");
        await identity.SetTwoFactorEnabledAsync("u1", true);
        await identity.CreateRecoveryCodesAsync("u1", 3);

        Assert.True((await new ResetTwoFactorKey(identity, session, Access.As("u1")).ExecuteAsync(Password)).Succeeded);

        Assert.Equal("KEY2", identity.Keys["u1"]);
        Assert.Equal((false, EnableTwoFactor.RecoveryCodeCount), (identity.TwoFactor["u1"].Enabled, identity.TwoFactor["u1"].RecoveryCodesLeft));
        Assert.Equal(["u1"], session.Refreshed);
    }

    [Fact]
    public async Task RecoveryCodesOnlyWithTwoFactorEnabled()
    {
        AddAccount("u1");
        var create = new CreateRecoveryCodes(identity, Access.As("u1"));

        Assert.Equal(AppErrors.NotFound, (await create.ExecuteAsync(Password)).Error);
        await identity.SetTwoFactorEnabledAsync("u1", true);
        Assert.Equal(EnableTwoFactor.RecoveryCodeCount, (await create.ExecuteAsync(Password)).Value!.Count);
    }

    [Fact]
    public async Task StatusCombinesIdentityStateWithRoleRule()
    {
        AddAccount("admin", BuiltInRoles.Admin);
        await identity.ResetAuthenticatorKeyAsync("admin");

        var status = await new GetTwoFactorStatus(identity, Policy, Access.As("admin")).ExecuteAsync();

        Assert.Equal(new TwoFactorStatus(false, true, 0, true), status);
        Assert.Null(await new GetTwoFactorStatus(identity, Policy, Access.As("nieznane")).ExecuteAsync());
    }
}
