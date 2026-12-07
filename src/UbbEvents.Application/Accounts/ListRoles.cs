using UbbEvents.Application.Security;

namespace UbbEvents.Application.Accounts;

[RequiresAdmin]
public sealed class ListRoles(IAccountDirectory directory, AccessGuard guard)
{
    public async Task<IReadOnlyList<RoleItem>> ExecuteAsync(CancellationToken ct = default)
    {
        await guard.EnsureAsync<ListRoles>(ct);
        return await directory.ListRolesAsync(ct);
    }
}
