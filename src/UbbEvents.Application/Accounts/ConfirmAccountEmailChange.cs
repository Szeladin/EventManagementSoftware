using UbbEvents.Application.Security;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Accounts;

[Anonymous]
public sealed class ConfirmAccountEmailChange(IAccountIdentity identity, ISessionSignIn session, AccountEmails emails)
{
    public async Task<bool> ExecuteAsync(string userId, string newEmail, string token, CancellationToken ct = default)
    {
        if (await identity.FindAsync(userId, ct) is not { } account || !(await identity.ChangeEmailAsync(userId, newEmail, token, ct)).Succeeded)
        {
            return false;
        }

        await session.RefreshAsync(userId, ct);
        await emails.SendAsync(account, EmailKinds.EmailChanged, null, ct);
        return true;
    }
}
