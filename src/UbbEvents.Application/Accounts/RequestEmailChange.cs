using UbbEvents.Application.Security;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Accounts;

public enum EmailChangeRequest
{
    Unchanged,
    LinkSent,
    AccountNotFound,
    IncorrectPassword,
}

[SignedIn]
public sealed class RequestEmailChange(IAccountIdentity identity, IAccountLinks links, AccountEmails emails, AccessGuard guard)
{
    public async Task<EmailChangeRequest> ExecuteAsync(string newEmail, string password, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<RequestEmailChange>(ct);

        if (await identity.FindAsync(userId, ct) is not { } account)
        {
            return EmailChangeRequest.AccountNotFound;
        }

        if (!await identity.CheckPasswordAsync(userId, password, ct))
        {
            return EmailChangeRequest.IncorrectPassword;
        }

        newEmail = newEmail.Trim();
        if (string.Equals(newEmail, account.Email, StringComparison.OrdinalIgnoreCase))
        {
            return EmailChangeRequest.Unchanged;
        }

        if (await identity.FindByEmailAsync(newEmail, ct) is null)
        {
            var token = await identity.CreateEmailChangeTokenAsync(userId, newEmail, ct);
            await emails.SendAsync(account, newEmail, EmailKinds.Confirm, links.ConfirmEmailChange(userId, newEmail, token), ct);
        }

        return EmailChangeRequest.LinkSent;
    }
}
