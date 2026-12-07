using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Locations;

[RequiresPermission(Permissions.ManageLocations)]
public sealed class ListBuildings(ILocationQueries queries, AccessGuard guard)
{
    public async Task<IReadOnlyList<BuildingItem>> ExecuteAsync(CancellationToken ct = default)
    {
        await guard.EnsureAsync<ListBuildings>(ct);
        return await queries.ListBuildingsAsync(ct);
    }
}
