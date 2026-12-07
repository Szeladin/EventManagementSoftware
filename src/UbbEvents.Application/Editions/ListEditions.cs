using UbbEvents.Application.Common;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Editions;

[RequiresPermission(Permissions.ManageEditions)]
public sealed class ListEditions(IEditionQueries queries, TimeProvider time, AccessGuard guard)
{
    public async Task<IReadOnlyList<EditionListItem>> ExecuteAsync(CancellationToken ct = default)
    {
        await guard.EnsureAsync<ListEditions>(ct);
        return await queries.ListAsync(time.Today(), ct);
    }
}