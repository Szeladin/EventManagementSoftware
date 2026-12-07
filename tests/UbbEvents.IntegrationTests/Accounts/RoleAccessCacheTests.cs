using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Accounts;
using UbbEvents.Domain.Accounts;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Accounts;

[Collection(DatabaseCollection.Name)]
public sealed class RoleAccessCacheTests(DatabaseFixture fixture)
{
    [LocalDbFact]
    public async Task SeededRolesComeWithPermissionsAndTwoFactor()
    {
        var cache = fixture.Services.GetRequiredService<IRoleAccessProvider>();

        var roles = await cache.GetAsync([BuiltInRoles.Admin, BuiltInRoles.Coordinator, BuiltInRoles.User, "No such role"]);

        Assert.Equal([BuiltInRoles.Admin, BuiltInRoles.Coordinator, BuiltInRoles.User], roles.Select(r => r.Name));
        var admin = roles[0];
        Assert.True(admin.RequiresTwoFactor);
        Assert.Equal(Permissions.All.Count, admin.Permissions.Count);
        Assert.True(roles[1].IsScoped);
        Assert.Empty(roles[2].Permissions);
    }

    [LocalDbFact]
    public async Task RoleNamesAreCaseInsensitive()
    {
        var cache = fixture.Services.GetRequiredService<IRoleAccessProvider>();

        var roles = await cache.GetAsync(["admin"]);

        Assert.Single(roles);
    }

    [LocalDbFact]
    public async Task RoleSettingIsReadAgainAfterInvalidate()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();
        var cache = scope.ServiceProvider.GetRequiredService<IRoleAccessProvider>();
        var coordinator = (await roles.FindByNameAsync(BuiltInRoles.Coordinator))!;
        Assert.True((await cache.GetAsync([BuiltInRoles.Coordinator]))[0].RequiresTwoFactor);

        coordinator.RequiresTwoFactor = false;
        await roles.UpdateAsync(coordinator);
        try
        {
            Assert.True((await cache.GetAsync([BuiltInRoles.Coordinator]))[0].RequiresTwoFactor);
            cache.Invalidate();
            Assert.False((await cache.GetAsync([BuiltInRoles.Coordinator]))[0].RequiresTwoFactor);
        }
        finally
        {
            coordinator.RequiresTwoFactor = true;
            await roles.UpdateAsync(coordinator);
            cache.Invalidate();
        }
    }
}
