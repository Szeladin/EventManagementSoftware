using UbbEvents.Application.Security;

namespace UbbEvents.Application.Accounts;

[RequiresAdmin]
public sealed class ListCoordinatorScopes(ICoordinatorScopeQueries queries, AccessGuard guard)
{
    public async Task<IReadOnlyList<CoordinatorScopeItem>> ExecuteAsync(string userId, CancellationToken ct = default)
    {
        await guard.EnsureAsync<ListCoordinatorScopes>(ct);
        return await queries.ListAsync(userId, ct);
    }
}