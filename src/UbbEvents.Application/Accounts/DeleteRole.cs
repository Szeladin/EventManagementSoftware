using UbbEvents.Application.Common;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Accounts;

[RequiresAdmin]
public sealed class DeleteRole(IAccountDirectory directory, IRoleAccessProvider access, IAccessChanges changes, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(string roleId, CancellationToken ct = default)
    {
        await guard.EnsureAsync<DeleteRole>(ct);

        if (await directory.GetRoleAsync(roleId, ct) is not { } role)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        var allowed = Result.Try(() => RoleRules.EnsureDeletable(role.Name, role.UserCount));
        if (!allowed.Succeeded)
        {
            return allowed;
        }

        var result = await directory.DeleteRoleAsync(roleId, ct);
        if (result.Succeeded)
        {
            access.Invalidate();
            changes.NotifyRoles();
        }

        return result;
    }
}
