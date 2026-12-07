using UbbEvents.Application.Security;

namespace UbbEvents.Application.Accounts;

[SignedIn]
public sealed class ChangeAccountPassword(IAccountIdentity identity, ISessionSignIn session, AccessGuard guard)
{
    public async Task<AccountResult> ExecuteAsync(string currentPassword, string newPassword, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<ChangeAccountPassword>(ct);

        var result = await identity.ChangePasswordAsync(userId, currentPassword, newPassword, ct);
        if (result.Succeeded)
        {
            await session.KeepOnlyThisAsync(userId, ct);
        }

        return result;
    }
}
