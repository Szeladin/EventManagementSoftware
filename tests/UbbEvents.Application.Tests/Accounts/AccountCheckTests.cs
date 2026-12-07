using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;

namespace UbbEvents.Application.Tests.Accounts;

public sealed class AccountCheckTests
{
    private readonly FakeDirectory directory = new();
    private readonly FakeAccess access = new();

    public AccountCheckTests()
    {
        access.Roles.Add(RoleAccess.Create(BuiltInRoles.Admin, requiresTwoFactor: true, isScoped: false, []));
        access.Roles.Add(RoleAccess.Create(BuiltInRoles.User, requiresTwoFactor: false, isScoped: false, []));
        access.Roles.Add(RoleAccess.Create("Opiekun sal", requiresTwoFactor: false, isScoped: false, [Permissions.ManageLocations]));
    }

    private Task<bool> TwoFactorRequiredAsync(string userId) =>
        new TwoFactorPolicy(directory, access).RequiredForAsync(userId);

    private Task<Result> DeletionAsync(string userId) => new CheckAccountDeletion(new AccountDeletionPolicy(directory), Access.As(userId)).ExecuteAsync();

    [Fact]
    public async Task RoleRequiringTwoFactorMakesItRequired()
    {
        directory.Add("admin", BuiltInRoles.Admin, BuiltInRoles.User);

        Assert.True(await TwoFactorRequiredAsync("admin"));
    }

    [Fact]
    public async Task RolesWithoutRequirementDoNotRequireTwoFactor()
    {
        directory.Add("anna", BuiltInRoles.User, "Opiekun sal");

        Assert.False(await TwoFactorRequiredAsync("anna"));
    }

    [Fact]
    public async Task MissingAccountDoesNotRequireTwoFactor()
    {
        Assert.False(await TwoFactorRequiredAsync("nobody"));
    }

    [Fact]
    public async Task OrdinaryUserCanDeleteOwnAccount()
    {
        directory.Add("anna", BuiltInRoles.User);

        Assert.True((await DeletionAsync("anna")).Succeeded);
    }

    [Fact]
    public async Task AdministratorCanDeleteWhenAnotherActiveAdministratorExists()
    {
        directory.Add("admin", BuiltInRoles.Admin, BuiltInRoles.User);
        directory.Add("admin2", BuiltInRoles.Admin);

        Assert.True((await DeletionAsync("admin")).Succeeded);
    }

    [Fact]
    public async Task LastActiveAdministratorCannotDeleteOwnAccount()
    {
        directory.Add("admin", BuiltInRoles.Admin, BuiltInRoles.User);
        directory.Add("anna", BuiltInRoles.User);
        directory.Accounts["admin2"] = directory.Add("admin2", BuiltInRoles.Admin) with { IsBlocked = true };

        Assert.Equal(DomainErrors.LastAdministrator, (await DeletionAsync("admin")).Error);
    }

    [Fact]
    public async Task MissingAccountIsNotFound()
    {
        Assert.Equal(AppErrors.NotFound, (await DeletionAsync("nobody")).Error);
    }
}
