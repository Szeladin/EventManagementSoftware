using UbbEvents.Application.Security;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Accounts;

[Anonymous]
public sealed class RequestPasswordReset(IAccountIdentity identity, IAccountLinks links, AccountEmails emails)
{
    public async Task ExecuteAsync(string email, CancellationToken ct = default)
    {
        if (await identity.FindByEmailAsync(email, ct) is not { EmailConfirmed: true } account)
        {
            return;
        }

        var token = await identity.CreatePasswordResetTokenAsync(account.Id, ct);
        await emails.SendAsync(account, EmailKinds.Reset, links.ResetPassword(account.Id, token), ct);
    }
}
