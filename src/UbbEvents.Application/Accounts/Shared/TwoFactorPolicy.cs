using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Accounts;

public sealed class TwoFactorPolicy(IAccountDirectory directory, IRoleAccessProvider roles)
{
    public async Task<bool> RequiredForAsync(string userId, CancellationToken ct = default) =>
        await directory.GetAsync(userId, ct) is { } account
        && RoleAccess.RequiresTwoFactorFor(await roles.GetAsync(account.Roles, ct));
}
