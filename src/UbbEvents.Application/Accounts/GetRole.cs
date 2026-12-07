using UbbEvents.Application.Security;

namespace UbbEvents.Application.Accounts;

[RequiresAdmin]
public sealed class GetRole(IAccountDirectory directory, AccessGuard guard)
{
    public async Task<RoleItem?> ExecuteAsync(string roleId, CancellationToken ct = default)
    {
        await guard.EnsureAsync<GetRole>(ct);
        return await directory.GetRoleAsync(roleId, ct);
    }
}
