using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Tests.Accounts;

public class RoleRulesTests
{
    private static RoleDefinition Definition(string name, params string[] permissions) =>
        new(name, " opis ", RequiresTwoFactor: true, IsScoped: false, permissions);

    [Fact]
    public void NormalizeTrimsTextAndRemovesDuplicatePermissions()
    {
        var role = RoleRules.Normalize(null, Definition("  Redaktor  ", Permissions.ManageEmails, Permissions.ManageEmails));

        Assert.Equal("Redaktor", role.Name);
        Assert.Equal("opis", role.Description);
        Assert.Equal([Permissions.ManageEmails], role.Permissions);
    }

    [Fact]
    public void NormalizeRequiresName()
    {
        var ex = Assert.Throws<DomainException>(() => RoleRules.Normalize(null, Definition(" ")));

        Assert.Equal(DomainErrors.NameRequired, ex.Code);
    }

    [Fact]
    public void NormalizeRejectsUnknownPermission()
    {
        var ex = Assert.Throws<DomainException>(() => RoleRules.Normalize(null, Definition("Redaktor", "accounts.manage")));

        Assert.Equal(DomainErrors.UnknownPermission, ex.Code);
    }

    [Theory]
    [InlineData(BuiltInRoles.Admin)]
    [InlineData(BuiltInRoles.User)]
    public void LockedRolesCannotBeChanged(string name)
    {
        var ex = Assert.Throws<DomainException>(() => RoleRules.Normalize(name, Definition(name)));

        Assert.Equal(DomainErrors.RoleLocked, ex.Code);
    }

    [Fact]
    public void BuiltInRoleKeepsItsName()
    {
        var ex = Assert.Throws<DomainException>(() =>
            RoleRules.Normalize(BuiltInRoles.Coordinator, Definition("Opiekun")));

        Assert.Equal(DomainErrors.RoleNameFixed, ex.Code);
    }

    [Fact]
    public void BuiltInRoleCanChangePermissions()
    {
        var role = RoleRules.Normalize(
            BuiltInRoles.Coordinator, Definition(BuiltInRoles.Coordinator, Permissions.ManageDictionaries));

        Assert.Equal([Permissions.ManageDictionaries], role.Permissions);
    }

    [Fact]
    public void CoordinatorRolesKeepTwoFactorAndScope()
    {
        var off = new RoleDefinition(BuiltInRoles.Coordinator, null, RequiresTwoFactor: false, IsScoped: false, []);

        var coordinator = RoleRules.Normalize(BuiltInRoles.Coordinator, off);
        var chief = RoleRules.Normalize(BuiltInRoles.ChiefCoordinator, off with { Name = BuiltInRoles.ChiefCoordinator });
        var custom = RoleRules.Normalize(null, off with { Name = "Opiekun" });

        Assert.Equal((true, true), (coordinator.RequiresTwoFactor, coordinator.IsScoped));
        Assert.Equal((true, false), (chief.RequiresTwoFactor, chief.IsScoped));
        Assert.Equal((false, false), (custom.RequiresTwoFactor, custom.IsScoped));
    }

    [Fact]
    public void NewRoleCannotTakeBuiltInName()
    {
        var ex = Assert.Throws<DomainException>(() => RoleRules.Normalize(null, Definition("admin")));

        Assert.Equal(DomainErrors.RoleNameReserved, ex.Code);
    }

    [Fact]
    public void BuiltInRoleCannotBeDeleted()
    {
        var ex = Assert.Throws<DomainException>(() => RoleRules.EnsureDeletable(BuiltInRoles.ChiefCoordinator, 0));

        Assert.Equal(DomainErrors.RoleBuiltIn, ex.Code);
    }

    [Fact]
    public void RoleInUseCannotBeDeleted()
    {
        var ex = Assert.Throws<DomainException>(() => RoleRules.EnsureDeletable("Redaktor", 2));

        Assert.Equal(DomainErrors.RoleInUse, ex.Code);
    }

    [Fact]
    public void UnusedCustomRoleCanBeDeleted() => RoleRules.EnsureDeletable("Redaktor", 0);

    [Theory]
    [InlineData(BuiltInRoles.Coordinator, true, true)]
    [InlineData(BuiltInRoles.ChiefCoordinator, true, false)]
    [InlineData(BuiltInRoles.User, false, false)]
    [InlineData("Opiekun", false, false)]
    public void OnlyCoordinatorRolesHaveFixedSettings(string name, bool twoFactor, bool scoped)
    {
        Assert.Equal((twoFactor, scoped), (RoleRules.AlwaysRequiresTwoFactor(name), RoleRules.AlwaysScoped(name)));
    }

    [Theory]
    [InlineData("Administrator")]
    [InlineData("ADMINISTRATOR")]
    [InlineData("Koordynator  główny")]
    [InlineData("chief coordinator")]
    [InlineData("coordinator")]
    [InlineData("koordynator")]
    [InlineData("użytkownik")]
    public void NamesShownForBuiltInRolesAreReserved(string name)
    {
        var fresh = Assert.Throws<DomainException>(() => RoleRules.Normalize(null, Definition(name)));
        var renamed = Assert.Throws<DomainException>(() => RoleRules.Normalize("Opiekun", Definition(name)));

        Assert.Equal((DomainErrors.RoleNameReserved, DomainErrors.RoleNameReserved), (fresh.Code, renamed.Code));
    }

    [Fact]
    public void SimilarNameIsAllowed()
    {
        Assert.Equal("Administrator sal", RoleRules.Normalize(null, Definition("Administrator sal")).Name);
    }
}
