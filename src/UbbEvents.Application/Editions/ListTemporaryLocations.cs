using UbbEvents.Application.Locations;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Editions;

[RequiresPermission(Permissions.ManageEditions)]
public sealed class ListTemporaryLocations(ILocationQueries queries, AccessGuard guard)
{
    public async Task<IReadOnlyList<TemporaryLocationItem>> ExecuteAsync(int editionId, CancellationToken ct = default)
    {
        await guard.EnsureAsync<ListTemporaryLocations>(ct);
        return await queries.ListTemporaryAsync(editionId, ct);
    }
}