using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Domain.Accounts;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Accounts;

[Collection(DatabaseCollection.Name)]
public sealed class AccountDirectoryTests(DatabaseFixture fixture)
{
    private static Task<ApplicationUser> CreateAsync(IServiceProvider services, string lastName, params string[] roles) =>
        TestUsers.CreateAsync(services, "Jan", lastName, roles: roles);

    private static async Task<Result> BlockAsync(IServiceProvider services, string userId)
    {
        await using var scope = services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        return await scope.ServiceProvider.GetRequiredService<SetAccountBlocked>().ExecuteAsync(new SetAccountBlockedInput(userId, Blocked: true));
    }

    [LocalDbFact]
    public async Task ListFindsByNameAndRole()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var lastName = $"Szukany{Guid.NewGuid():N}"[..20];
        var user = await CreateAsync(scope.ServiceProvider, lastName, BuiltInRoles.User, BuiltInRoles.Coordinator);
        var directory = scope.ServiceProvider.GetRequiredService<IAccountDirectory>();

        var byName = await directory.ListAsync(new AccountQuery(lastName, null, 0, 10));
        var byRoleAndName = await directory.ListAsync(new AccountQuery(lastName, BuiltInRoles.Admin, 0, 10));

        var found = Assert.Single(byName.Items);
        Assert.Equal(user.Id, found.Id);
        Assert.Equal([BuiltInRoles.Coordinator, BuiltInRoles.User], found.Roles);
        Assert.Empty(byRoleAndName.Items);
    }

    [LocalDbFact]
    public async Task EveryWordOfTheSearchMustMatch()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var lastName = $"Szukany{Guid.NewGuid():N}"[..20];
        var user = await CreateAsync(scope.ServiceProvider, lastName, BuiltInRoles.User);
        var directory = scope.ServiceProvider.GetRequiredService<IAccountDirectory>();

        async Task<string[]> FindAsync(string search) =>
            [.. (await directory.ListAsync(new AccountQuery(search, null, 0, 10))).Items.Select(i => i.Id)];

        Assert.Equal([user.Id], await FindAsync($"Jan {lastName}"));
        Assert.Equal([user.Id], await FindAsync($"  {lastName.ToUpperInvariant()}\tja "));
        Assert.Equal([user.Id], await FindAsync($"{user.Email![..12]} {lastName}"));
        Assert.Empty(await FindAsync($"Ewelina {lastName}"));
    }

    [LocalDbFact]
    public async Task RolesAreReplacedAndBlockingChangesSecurityStamp()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var user = await CreateAsync(scope.ServiceProvider, "Zmieniany", BuiltInRoles.User, BuiltInRoles.Coordinator);
        var stamp = user.SecurityStamp;
        var directory = scope.ServiceProvider.GetRequiredService<IAccountDirectory>();

        await directory.SetRolesAsync(user.Id, [BuiltInRoles.User, BuiltInRoles.ChiefCoordinator]);
        Assert.True((await BlockAsync(scope.ServiceProvider, user.Id)).Succeeded);

        var account = (await directory.GetAsync(user.Id))!;
        Assert.Equal([BuiltInRoles.ChiefCoordinator, BuiltInRoles.User], account.Roles);
        Assert.True(account.IsBlocked);
        await using var fresh = fixture.Services.CreateAsyncScope();
        var stored = await fresh.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(user.Id);
        Assert.NotEqual(stamp, stored!.SecurityStamp);
    }

    [LocalDbFact]
    public async Task AdminChangesWaitForEachOther()
    {
        var directory = fixture.Services.GetRequiredService<IAccountDirectory>();
        var first = await directory.LockAdminChangesAsync();

        var second = directory.LockAdminChangesAsync();
        await Assert.ThrowsAsync<TimeoutException>(() => second.WaitAsync(TimeSpan.FromSeconds(1)));

        await first.DisposeAsync();
        await (await second.WaitAsync(TimeSpan.FromSeconds(10))).DisposeAsync();
    }

    [LocalDbFact]
    public async Task BlockedAdministratorDoesNotCountAsActive()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var directory = scope.ServiceProvider.GetRequiredService<IAccountDirectory>();
        var admin = (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync(DatabaseFixture.AdminEmail))!;
        await using (var db = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync())
        {
            var adminRole = await db.Roles.Where(r => r.Name == BuiltInRoles.Admin).Select(r => r.Id).SingleAsync();
            await db.UserRoles.Where(ur => ur.RoleId == adminRole && ur.UserId != admin.Id).ExecuteDeleteAsync();
        }

        var second = await CreateAsync(scope.ServiceProvider, "Drugi", BuiltInRoles.User, BuiltInRoles.Admin);
        try
        {
            Assert.True(await directory.AnotherActiveAdminExistsAsync(admin.Id));

            Assert.True((await BlockAsync(scope.ServiceProvider, second.Id)).Succeeded);

            Assert.False(await directory.AnotherActiveAdminExistsAsync(admin.Id));
        }
        finally
        {
            await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().DeleteAsync(second);
        }
    }

    [LocalDbFact]
    public async Task CustomRoleIsSavedWithPermissionsAndDeleted()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var directory = scope.ServiceProvider.GetRequiredService<IAccountDirectory>();
        var name = $"Rola {Guid.NewGuid():N}"[..20];

        var id = (await directory.SaveRoleAsync(null, new RoleDefinition(name, "Opis", false, false, [Permissions.ManageLocations]), null)).Value!;
        var version = (await directory.GetRoleAsync(id))!.Version;
        var changed = new RoleDefinition(name, null, false, true, [Permissions.ManageDictionaries]);
        Assert.Equal(AppErrors.Concurrency, (await directory.SaveRoleAsync(id, changed, null)).Error);
        Assert.True((await directory.SaveRoleAsync(id, changed, version)).Succeeded);
        Assert.Equal(AppErrors.Concurrency, (await directory.SaveRoleAsync(id, changed with { Permissions = [Permissions.ManageEmails] }, version)).Error);

        var role = (await directory.GetRoleAsync(id))!;
        Assert.Equal((name, false, true, 0), (role.Name, role.RequiresTwoFactor, role.IsScoped, role.UserCount));
        Assert.Equal([Permissions.ManageDictionaries], role.Permissions);
        Assert.True(await directory.RoleNameTakenAsync(name.ToUpperInvariant(), null));
        Assert.False(await directory.RoleNameTakenAsync(name, id));

        await directory.DeleteRoleAsync(id);

        Assert.Null(await directory.GetRoleAsync(id));
    }

    [LocalDbFact]
    public async Task BuiltInRolesComeFirstWithEffectiveSettings()
    {
        await using var scope = fixture.Services.CreateAsyncScope();

        var roles = await scope.ServiceProvider.GetRequiredService<IAccountDirectory>().ListRolesAsync();

        Assert.Equal(BuiltInRoles.All, roles.Take(4).Select(r => r.Name));
        var admin = roles[0];
        Assert.True(admin is { IsLocked: true, RequiresTwoFactor: true });
        Assert.Equal(Permissions.All.Count, admin.Permissions.Count);
    }
}