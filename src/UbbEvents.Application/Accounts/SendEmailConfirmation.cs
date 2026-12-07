using UbbEvents.Application.Security;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Accounts;

[Anonymous]
public sealed class SendEmailConfirmation(IAccountIdentity identity, IAccountLinks links, AccountEmails emails)
{
    public async Task ExecuteAsync(string email, CancellationToken ct = default)
    {
        if (await identity.FindByEmailAsync(email, ct) is not { EmailConfirmed: false } account)
        {
            return;
        }

        var token = await identity.CreateEmailConfirmationTokenAsync(account.Id, ct);
        await emails.SendAsync(account, EmailKinds.Confirm, links.ConfirmEmail(account.Id, token), ct);
    }
}
