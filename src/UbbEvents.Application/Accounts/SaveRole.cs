using UbbEvents.Application.Common;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Accounts;

public sealed record SaveRoleInput(string? RoleId, RoleDefinition Role, string? Version = null);

[RequiresAdmin]
public sealed class SaveRole(IAccountDirectory directory, IRoleAccessProvider access, IAccessChanges changes, AccessGuard guard)
{
    public async Task<Result<string>> ExecuteAsync(SaveRoleInput input, CancellationToken ct = default)
    {
        await guard.EnsureAsync<SaveRole>(ct);

        RoleItem? existing = null;
        if (input.RoleId is not null)
        {
            existing = await directory.GetRoleAsync(input.RoleId, ct);
            if (existing is null)
            {
                return Result.Fail<string>(AppErrors.NotFound);
            }
        }

        var normalized = Result.Try(() => RoleRules.Normalize(existing?.Name, input.Role));
        if (!normalized.Succeeded)
        {
            return Result.Fail<string>(normalized.Error!);
        }

        var role = normalized.Value!;
        if (await directory.RoleNameTakenAsync(role.Name, input.RoleId, ct))
        {
            return Result.Fail<string>(AppErrors.DuplicateName);
        }

        var saved = await directory.SaveRoleAsync(input.RoleId, role, input.Version, ct);
        if (!saved.Succeeded)
        {
            return saved;
        }

        if (existing is not null && existing.Name != role.Name)
        {
            foreach (var userId in await directory.RoleHoldersAsync(existing.Id, ct))
            {
                changes.NotifyUser(userId, sessionEnded: false);
            }
        }

        access.Invalidate();
        changes.NotifyRoles();
        return saved;
    }
}
