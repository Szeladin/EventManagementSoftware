using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Tests.Accounts;

public class AccessRulesTests
{
    private static RoleAccess Role(string name, bool twoFactor, params string[] permissions) =>
        RoleAccess.Create(name, twoFactor, isScoped: false, permissions);

    [Fact]
    public void AdminAlwaysHasAllPermissionsAndRequiresTwoFactor()
    {
        var admin = RoleAccess.Create(BuiltInRoles.Admin, requiresTwoFactor: false, isScoped: true, []);

        Assert.True(admin.RequiresTwoFactor);
        Assert.False(admin.IsScoped);
        Assert.Equal(Permissions.All.Count, admin.Permissions.Count);
    }

    [Fact]
    public void UserRoleNeverGrantsPermissions()
    {
        var user = RoleAccess.Create(BuiltInRoles.User, requiresTwoFactor: true, isScoped: false, [Permissions.ManageEditions]);

        Assert.False(user.RequiresTwoFactor);
        Assert.Empty(user.Permissions);
    }

    [Fact]
    public void UnknownPermissionsAreIgnored()
    {
        var role = Role("Redaktor", false, Permissions.ManageDictionaries, "nieznane");

        Assert.Equal([Permissions.ManageDictionaries], role.Permissions);
    }

    [Fact]
    public void PermissionFromTwoFactorRoleNeedsTwoFactorSession()
    {
        var roles = new[] { Role("Redaktor", true, Permissions.ManageDictionaries) };

        Assert.False(RoleAccess.HasPermission(roles, Permissions.ManageDictionaries, sessionHasTwoFactor: false));
        Assert.True(RoleAccess.HasPermission(roles, Permissions.ManageDictionaries, sessionHasTwoFactor: true));
    }

    [Fact]
    public void PermissionFromRoleWithoutTwoFactorWorksInAnySession()
    {
        var roles = new[] { Role("Redaktor", false, Permissions.ManageDictionaries) };

        Assert.True(RoleAccess.HasPermission(roles, Permissions.ManageDictionaries, sessionHasTwoFactor: false));
        Assert.False(RoleAccess.HasPermission(roles, Permissions.ManageEditions, sessionHasTwoFactor: true));
    }

    [Fact]
    public void PermissionsOfSeveralRolesAddUp()
    {
        var roles = new[]
        {
            Role("Słowniki", false, Permissions.ManageDictionaries),
            Role("Sale", true, Permissions.ManageLocations),
        };

        Assert.True(RoleAccess.HasPermission(roles, Permissions.ManageDictionaries, sessionHasTwoFactor: false));
        Assert.False(RoleAccess.HasPermission(roles, Permissions.ManageLocations, sessionHasTwoFactor: false));
        Assert.True(RoleAccess.HasPermission(roles, Permissions.ManageLocations, sessionHasTwoFactor: true));
        Assert.True(RoleAccess.RequiresTwoFactorFor(roles));
    }

    [Fact]
    public void PanelAccessNeedsAtLeastOnePermission()
    {
        var empty = new[] { Role("Pusta", false), Role(BuiltInRoles.User, false) };
        var editor = new[] { Role("Redaktor", false, Permissions.ManageEmails) };

        Assert.False(RoleAccess.HasPanelAccess(empty, sessionHasTwoFactor: true));
        Assert.True(RoleAccess.HasPanelAccess(editor, sessionHasTwoFactor: false));
    }

    [Theory]
    [InlineData(BuiltInRoles.User, false, true)]
    [InlineData("user", true, true)]
    [InlineData(BuiltInRoles.Admin, true, true)]
    [InlineData(BuiltInRoles.Admin, false, false)]
    [InlineData(BuiltInRoles.Coordinator, true, false)]
    public void UserRoleAndOwnAdminRoleAreFixed(string role, bool actingOnSelf, bool expected) =>
        Assert.Equal(expected, AccountRules.IsFixedRole(role, actingOnSelf));

    [Fact]
    public void PlanRolesAlwaysKeepsUserRole()
    {
        var roles = AccountRules.PlanRoles(false, [BuiltInRoles.User], ["Redaktor"], anotherActiveAdminExists: true);

        Assert.Equal(["Redaktor", BuiltInRoles.User], roles);
    }

    [Fact]
    public void PlanRolesRejectsRemovingOwnAdminRole()
    {
        var ex = Assert.Throws<DomainException>(() =>
            AccountRules.PlanRoles(true, [BuiltInRoles.Admin, BuiltInRoles.User], [BuiltInRoles.User], anotherActiveAdminExists: true));

        Assert.Equal(DomainErrors.CannotRemoveOwnAdminRole, ex.Code);
    }

    [Fact]
    public void PlanRolesRejectsRemovingLastAdministrator()
    {
        var ex = Assert.Throws<DomainException>(() =>
            AccountRules.PlanRoles(false, [BuiltInRoles.Admin], [], anotherActiveAdminExists: false));

        Assert.Equal(DomainErrors.LastAdministrator, ex.Code);
    }

    [Fact]
    public void PlanRolesAllowsRemovingAdminWhenAnotherExists()
    {
        var roles = AccountRules.PlanRoles(false, [BuiltInRoles.Admin], [], anotherActiveAdminExists: true);

        Assert.Equal([BuiltInRoles.User], roles);
    }

    [Fact]
    public void LastAdministratorCannotDeleteOwnAccount()
    {
        var ex = Assert.Throws<DomainException>(() => AccountRules.EnsureCanDeleteOwnAccount(isAdmin: true, anotherActiveAdminExists: false));

        Assert.Equal(DomainErrors.LastAdministrator, ex.Code);
    }

    [Fact]
    public void AdministratorCanDeleteOwnAccountWhenAnotherExists() =>
        AccountRules.EnsureCanDeleteOwnAccount(isAdmin: true, anotherActiveAdminExists: true);

    [Fact]
    public void OrdinaryUserCanAlwaysDeleteOwnAccount() =>
        AccountRules.EnsureCanDeleteOwnAccount(isAdmin: false, anotherActiveAdminExists: false);
}