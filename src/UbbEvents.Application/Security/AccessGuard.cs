using System.Reflection;
using UbbEvents.Application.Accounts;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Security;

public sealed class AccessGuard(ICurrentActor actor, IRoleAccessProvider roles)
{
    public async Task<Actor?> EnsureAsync<TUseCase>(CancellationToken ct = default)
    {
        var rule = typeof(TUseCase).GetCustomAttribute<UseCaseAccessAttribute>()
            ?? throw new InvalidOperationException($"{typeof(TUseCase).Name} nie deklaruje dostępu.");
        var current = actor.Current;

        var allowed = rule switch
        {
            AnonymousAttribute => true,
            InternalOnlyAttribute => actor.IsSystem,
            SignedInAttribute => current is not null,
            RequiresAdminAttribute => current is not null
                && RoleAccess.HasAdministration(await roles.GetAsync(current.Roles, ct), current.HasTwoFactor),
            RequiresPermissionAttribute permission => current is not null
                && RoleAccess.HasPermission(await roles.GetAsync(current.Roles, ct), permission.Permission, current.HasTwoFactor),
            RequiresAnyPermissionAttribute any => current is not null
                && await HasAnyAsync(current, any.Permissions, ct),
            _ => false,
        };

        return allowed ? current : throw new AccessDeniedException(typeof(TUseCase).Name);
    }

    private async Task<bool> HasAnyAsync(Actor current, IReadOnlyList<string> permissions, CancellationToken ct)
    {
        var granted = await roles.GetAsync(current.Roles, ct);
        return permissions.Any(p => RoleAccess.HasPermission(granted, p, current.HasTwoFactor));
    }

    public async Task<string> SignedInAsync<TUseCase>(CancellationToken ct = default) =>
        (await EnsureAsync<TUseCase>(ct))?.UserId ?? throw new AccessDeniedException(typeof(TUseCase).Name);
}
