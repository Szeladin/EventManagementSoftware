using UbbEvents.Application.Security;

namespace UbbEvents.Application.Accounts;

[Anonymous]
public sealed class ConfirmAccountEmail(IAccountIdentity identity)
{
    public async Task<bool> ExecuteAsync(string userId, string token, CancellationToken ct = default) =>
        await identity.FindAsync(userId, ct) is not null && (await identity.ConfirmEmailAsync(userId, token, ct)).Succeeded;
}
