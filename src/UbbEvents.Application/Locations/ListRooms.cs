using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Locations;

[RequiresPermission(Permissions.ManageLocations)]
public sealed class ListRooms(ILocationQueries queries, AccessGuard guard)
{
    public async Task<IReadOnlyList<RoomItem>> ExecuteAsync(int buildingId, CancellationToken ct = default)
    {
        await guard.EnsureAsync<ListRooms>(ct);
        return await queries.ListRoomsAsync(buildingId, ct);
    }
}
