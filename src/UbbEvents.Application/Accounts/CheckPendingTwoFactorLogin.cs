using UbbEvents.Application.Security;

namespace UbbEvents.Application.Accounts;

[Anonymous]
public sealed class CheckPendingTwoFactorLogin(ISessionSignIn session)
{
    public async Task<bool> ExecuteAsync(CancellationToken ct = default) => await session.PendingTwoFactorUserAsync(ct) is not null;
}
