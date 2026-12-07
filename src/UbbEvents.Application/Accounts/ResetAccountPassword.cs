using UbbEvents.Application.Common;
using UbbEvents.Application.Security;

namespace UbbEvents.Application.Accounts;

[Anonymous]
public sealed class ResetAccountPassword(IAccountIdentity identity, IAccessChanges changes)
{
    public async Task<bool> IsLinkValidAsync(string userId, string token, CancellationToken ct = default) =>
        await identity.IsPasswordResetTokenValidAsync(userId, token, ct);

    public async Task<AccountResult> ExecuteAsync(string userId, string token, string newPassword, CancellationToken ct = default)
    {
        if (await identity.FindAsync(userId, ct) is not { } account)
        {
            return AccountResult.Fail(AppErrors.NotFound);
        }

        var result = await identity.ResetPasswordAsync(account.Id, token, newPassword, ct);
        if (result.Succeeded)
        {
            changes.NotifyUser(account.Id, sessionEnded: true);
        }

        return result;
    }
}
