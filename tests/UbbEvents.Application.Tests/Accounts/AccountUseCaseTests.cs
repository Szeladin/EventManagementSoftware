using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Tests.Accounts;

public sealed class AccountUseCaseTests
{
    private readonly FakeDirectory directory = new();
    private readonly FakeChanges changes = new();
    private readonly FakeAccess access = new();
    private readonly FakeIdentity identity = new();
    private readonly FakeDatabase database = new();
    private readonly FakeComposer composer = new();

    private Task<Result> SetRolesAsync(string actor, string user, params string[] roles) =>
        new SetAccountRoles(
            directory, changes, access, identity, new AccountEmails(composer, database, new FakeTimeProvider()), new FakeLinks(),
            Access.Guard(Access.Admin with { UserId = actor })).ExecuteAsync(new SetAccountRolesInput(user, roles));

    private Task<Result> BlockAsync(string actor, string user, bool blocked = true) =>
        new SetAccountBlocked(directory, identity, database, changes, Access.Guard(Access.Admin with { UserId = actor }))
            .ExecuteAsync(new SetAccountBlockedInput(user, blocked));

    private void AddAccount(string id, params string[] roles)
    {
        directory.Add(id, roles);
        database.Accounts.Add(id);
    }

    private Task<Result<string>> SaveRoleAsync(string? id, string name) =>
        new SaveRole(directory, access, changes, Access.Guard(Access.Admin)).ExecuteAsync(
            new SaveRoleInput(id, new RoleDefinition(name, null, true, false, [Permissions.ManageLocations]), id is null ? null : "v7"));

    [Fact]
    public async Task RolesAreSavedWithUserRoleAndSessionIsRefreshed()
    {
        directory.Add("anna", BuiltInRoles.User);

        var result = await SetRolesAsync("admin", "anna", BuiltInRoles.Coordinator);

        Assert.True(result.Succeeded);
        Assert.Equal([BuiltInRoles.Coordinator, BuiltInRoles.User], directory.SavedRoles);
        Assert.Equal([("anna", false)], changes.Users);
    }

    private void AddPerson(string id, params string[] roles)
    {
        directory.Add(id, roles);
        identity.Add(id);
        access.Roles.AddRange(
        [
            RoleAccess.Create(BuiltInRoles.User, false, false, []),
            RoleAccess.Create(BuiltInRoles.Coordinator, true, true, [Permissions.DecideOffers]),
            RoleAccess.Create("Opiekun sal", false, false, [Permissions.ManageLocations]),
        ]);
    }

    [Fact]
    public async Task PersonWhoGetsThePanelIsToldWithTheNamesOfTheRoles()
    {
        AddPerson("anna", BuiltInRoles.User);

        await SetRolesAsync("admin", "anna", "Opiekun sal", BuiltInRoles.Coordinator);

        var request = Assert.Single(composer.Requests);
        Assert.Equal(
            (EmailKinds.PanelAccess, "anna@test.local", "https://test/admin"), (request.Kind, request.Recipient.Email, request.Url));
        Assert.Equal(["Koordynator, Opiekun sal"], request.Values!);
        Assert.Single(database.Emails.Queued);
    }

    [Fact]
    public async Task NextPanelRoleOrRoleWithoutPanelGivesNoEmail()
    {
        AddPerson("anna", BuiltInRoles.User, BuiltInRoles.Coordinator);
        AddPerson("jan", BuiltInRoles.User);

        Assert.True((await SetRolesAsync("admin", "anna", BuiltInRoles.Coordinator, "Opiekun sal")).Succeeded);
        await SetRolesAsync("admin", "jan", BuiltInRoles.User);

        Assert.Empty(composer.Requests);
    }

    [Fact]
    public async Task BlockedPersonGetsNoEmailAboutThePanel()
    {
        AddPerson("anna", BuiltInRoles.User);
        directory.Accounts["anna"] = directory.Accounts["anna"] with { IsBlocked = true };

        await SetRolesAsync("admin", "anna", BuiltInRoles.Coordinator);

        Assert.Empty(composer.Requests);
    }

    [Fact]
    public async Task AdministratorCannotRemoveOwnAdminRole()
    {
        directory.Add("admin", BuiltInRoles.Admin, BuiltInRoles.User);
        directory.Add("admin3", BuiltInRoles.Admin);

        var result = await SetRolesAsync("admin", "admin", BuiltInRoles.User);

        Assert.Equal(DomainErrors.CannotRemoveOwnAdminRole, result.Error);
        Assert.Null(directory.SavedRoles);
        Assert.Empty(changes.Users);
    }

    [Fact]
    public async Task LastActiveAdministratorKeepsTheRole()
    {
        directory.Add("admin2", BuiltInRoles.Admin, BuiltInRoles.User);

        var result = await SetRolesAsync("admin", "admin2", BuiltInRoles.User);

        Assert.Equal(DomainErrors.LastAdministrator, result.Error);
    }

    [Fact]
    public async Task AdministratorRuleIsCheckedAndSavedUnderLock()
    {
        AddAccount("admin2", BuiltInRoles.Admin, BuiltInRoles.User);
        directory.Add("admin3", BuiltInRoles.Admin);

        Assert.True((await SetRolesAsync("admin", "admin2", BuiltInRoles.User)).Succeeded);
        Assert.True(directory.CheckedUnderLock && directory.SavedUnderLock);

        Assert.True((await BlockAsync("admin", "admin2")).Succeeded);
        Assert.True(directory.CheckedUnderLock);
        Assert.Equal((2, false), (directory.AdminLocks, directory.AdminLockHeld));
    }

    [Fact]
    public async Task UnknownRoleOrAccountIsNotFound()
    {
        directory.Add("anna", BuiltInRoles.User);

        Assert.Equal(AppErrors.NotFound, (await SetRolesAsync("admin", "anna", "Nie ma takiej")).Error);
        Assert.Equal(AppErrors.NotFound, (await SetRolesAsync("admin", "nikt", BuiltInRoles.User)).Error);
    }

    [Fact]
    public async Task BlockingEndsSessions()
    {
        AddAccount("anna", BuiltInRoles.User);

        var result = await BlockAsync("admin", "anna");

        Assert.True(result.Succeeded);
        Assert.True(database.Accounts.Stored["anna"].IsBlocked);
        Assert.Equal(["anna"], identity.Revoked);
        Assert.Equal([("anna", true)], changes.Users);
    }

    [Fact]
    public async Task OwnAccountAndLastAdministratorCannotBeBlocked()
    {
        AddAccount("admin", BuiltInRoles.Admin);
        Assert.Equal(DomainErrors.CannotBlockSelf, (await BlockAsync("admin", "admin")).Error);

        directory.Accounts.Clear();
        AddAccount("admin2", BuiltInRoles.Admin);
        Assert.Equal(DomainErrors.LastAdministrator, (await BlockAsync("admin", "admin2")).Error);
        Assert.False(database.Accounts.Stored["admin2"].IsBlocked);
        Assert.Equal(0, database.Saves);
        Assert.Empty(identity.Revoked);
    }

    [Fact]
    public async Task UnblockingSkipsBlockRules()
    {
        AddAccount("admin", BuiltInRoles.Admin);
        database.Accounts.Stored["admin"].Block("other-admin", isAdmin: true, anotherActiveAdminExists: true);

        var result = await BlockAsync("admin", "admin", blocked: false);

        Assert.True(result.Succeeded);
        Assert.False(database.Accounts.Stored["admin"].IsBlocked);
        Assert.Equal([("admin", false)], changes.Users);
    }

    [Fact]
    public async Task FailedSaveKeepsSessions()
    {
        AddAccount("anna", BuiltInRoles.User);
        database.NextSave = Result.Fail(AppErrors.Concurrency);

        var result = await BlockAsync("admin", "anna");

        Assert.Equal(AppErrors.Concurrency, result.Error);
        Assert.Empty(identity.Revoked);
        Assert.Empty(changes.Users);
    }

    [Fact]
    public async Task BlockingUnknownAccountIsNotFound()
    {
        directory.Add("anna", BuiltInRoles.User);

        Assert.Equal(AppErrors.NotFound, (await BlockAsync("admin", "anna")).Error);
        Assert.Equal(AppErrors.NotFound, (await BlockAsync("admin", "nikt")).Error);
    }

    [Fact]
    public async Task SavedRoleRefreshesPermissionsEverywhere()
    {
        var result = await SaveRoleAsync(null, "  Obsługa sal  ");

        Assert.Equal("new-id", result.Value);
        Assert.Equal("Obsługa sal", directory.SavedRole!.Name);
        Assert.Equal((1, 1), (access.Invalidations, changes.RoleChanges));
        Assert.Empty(changes.Users);
    }

    [Fact]
    public async Task RenamedRoleRefreshesSessionsOfHolders()
    {
        await SaveRoleAsync("custom-id", "Opiekun budynków");

        Assert.Equal(["holder-1", "holder-2"], changes.Users.Select(u => u.UserId));
        Assert.Equal("v7", directory.SavedVersion);
    }

    [Fact]
    public async Task TakenOrReservedRoleNameIsRejected()
    {
        Assert.Equal(AppErrors.DuplicateName, (await SaveRoleAsync(null, "opiekun sal")).Error);
        Assert.Equal(DomainErrors.RoleNameReserved, (await SaveRoleAsync(null, BuiltInRoles.Admin)).Error);
        Assert.Equal(DomainErrors.RoleNameFixed, (await SaveRoleAsync("coord-id", "Kierownik")).Error);
        Assert.Equal(0, access.Invalidations);
    }

    [Fact]
    public async Task OnlyUnusedCustomRoleCanBeDeleted()
    {
        directory.Roles.Add(FakeDirectory.Role("empty-id", "Pusta"));
        var delete = new DeleteRole(directory, access, changes, Access.Guard(Access.Admin));

        Assert.Equal(DomainErrors.RoleBuiltIn, (await delete.ExecuteAsync("coord-id")).Error);
        Assert.Equal(DomainErrors.RoleInUse, (await delete.ExecuteAsync("custom-id")).Error);
        Assert.True((await delete.ExecuteAsync("empty-id")).Succeeded);
        Assert.Equal(("empty-id", 1), (directory.DeletedRole, access.Invalidations));
    }
}