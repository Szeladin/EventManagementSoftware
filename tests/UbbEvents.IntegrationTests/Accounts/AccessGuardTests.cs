using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Dictionaries;
using UbbEvents.Application.Locations;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Infrastructure.Security;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Accounts;

[Collection(DatabaseCollection.Name)]
public sealed class AccessGuardTests(DatabaseFixture fixture)
{
    [LocalDbFact]
    public async Task RoleCreatedInPanelGrantsOnlyItsPermission()
    {
        var role = $"Opiekun {Guid.NewGuid().ToString("N")[..6]}";
        await using var scope = fixture.Services.CreateAsyncScope();
        using (TestActors.AsAdmin())
        {
            var saved = await scope.ServiceProvider.GetRequiredService<SaveRole>()
                .ExecuteAsync(new SaveRoleInput(null, new RoleDefinition(role, null, false, false, [Permissions.ManageLocations])));
            Assert.True(saved.Succeeded);
        }

        using (ActorContext.Use(new Actor(Guid.NewGuid().ToString(), [role, BuiltInRoles.User], HasTwoFactor: false)))
        {
            var building = await scope.ServiceProvider.GetRequiredService<SaveBuilding>()
                .ExecuteAsync(new BuildingInput(null, $"Budynek {Guid.NewGuid().ToString("N")[..6]}", null));
            Assert.True(building.Succeeded);

            await Assert.ThrowsAsync<AccessDeniedException>(() => scope.ServiceProvider.GetRequiredService<SaveDictionaryEntry>()
                .ExecuteAsync(new DictionaryEntryInput(DictionaryKind.Unit, null, "Wydział", null, 1)));
            await Assert.ThrowsAsync<AccessDeniedException>(() => scope.ServiceProvider.GetRequiredService<ListAccounts>()
                .ExecuteAsync(new AccountQuery(null, null, 0, 10)));
        }
    }
}
