using UbbEvents.Application.Common;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Editions;

[RequiresPermission(Permissions.ManageEditions)]
public sealed class GetEdition(IEditionQueries queries, TimeProvider time, AccessGuard guard)
{
    public async Task<EditionDetails?> ExecuteAsync(int id, CancellationToken ct = default)
    {
        await guard.EnsureAsync<GetEdition>(ct);
        return await queries.GetAsync(id, time.Today(), ct);
    }
}