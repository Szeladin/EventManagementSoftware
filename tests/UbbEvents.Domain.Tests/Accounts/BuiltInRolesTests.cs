using UbbEvents.Domain.Accounts;

namespace UbbEvents.Domain.Tests.Accounts;

public class BuiltInRolesTests
{
    [Fact]
    public void DefaultsCoverEveryBuiltInRoleOnce()
    {
        Assert.Equal(BuiltInRoles.All, BuiltInRoles.Defaults.Select(r => r.Name));
    }

    [Fact]
    public void CoordinatorsRequireTwoFactorAndOnlyCoordinatorIsScoped()
    {
        var byName = BuiltInRoles.Defaults.ToDictionary(r => r.Name);

        Assert.All([BuiltInRoles.Admin, BuiltInRoles.ChiefCoordinator, BuiltInRoles.Coordinator], name => Assert.True(byName[name].RequiresTwoFactor));
        Assert.Equal([BuiltInRoles.Coordinator], BuiltInRoles.Defaults.Where(r => r.IsScoped).Select(r => r.Name));
        Assert.Empty(byName[BuiltInRoles.User].Permissions);
        Assert.All(BuiltInRoles.Defaults.SelectMany(r => r.Permissions), permission => Assert.True(Permissions.IsKnown(permission)));
    }
}
