using UbbEvents.Application.Accounts;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Tests.Accounts;

public sealed class PanelNoticeTests
{
    private readonly FakeIdentity identity = new();
    private readonly FakeAccess access = new();

    public PanelNoticeTests()
    {
        identity.Add("u1");
        access.Roles.AddRange(
        [
            RoleAccess.Create(BuiltInRoles.User, false, false, []),
            RoleAccess.Create(BuiltInRoles.Coordinator, true, true, [Permissions.DecideOffers]),
            RoleAccess.Create("Opiekun", false, false, [Permissions.ManageLocations]),
            RoleAccess.Create("Pusta", true, false, []),
        ]);
    }

    private Task<PanelNotice> NoticeAsync(bool twoFactor, params string[] roles) =>
        new GetPanelNotice(identity, access, new FakeActor(new Actor("u1", roles, twoFactor))).ExecuteAsync();

    [Fact]
    public async Task PersonWithPanelRoleIsAskedToSetUpTwoFactor()
    {
        Assert.Equal(PanelNotice.SetUpTwoFactor, await NoticeAsync(false, BuiltInRoles.User, BuiltInRoles.Coordinator));
    }

    [Fact]
    public async Task SessionWithoutCodeIsAskedToSignInAgain()
    {
        await identity.SetTwoFactorEnabledAsync("u1", true);

        Assert.Equal(PanelNotice.SignInWithCode, await NoticeAsync(false, BuiltInRoles.Coordinator));
        Assert.Equal(PanelNotice.None, await NoticeAsync(true, BuiltInRoles.Coordinator));
    }

    [Theory]
    [InlineData(BuiltInRoles.User)]
    [InlineData("Opiekun")]
    [InlineData("Pusta")]
    public async Task OtherRolesGiveNoNotice(string role)
    {
        Assert.Equal(PanelNotice.None, await NoticeAsync(false, role));
    }

    [Fact]
    public async Task GuestAndUnknownAccountGiveNoNotice()
    {
        Assert.Equal(PanelNotice.None, await new GetPanelNotice(identity, access, new FakeActor()).ExecuteAsync());
        Assert.Equal(PanelNotice.None, await new GetPanelNotice(
            identity, access, new FakeActor(new Actor("obcy", [BuiltInRoles.Coordinator], false))).ExecuteAsync());
    }
}
