using UbbEvents.Application.Security;

namespace UbbEvents.Application.Accounts;

[SignedIn]
public sealed class SignOutOtherSessions(IAccountIdentity identity, ISessionSignIn session, AccessGuard guard)
{
    public async Task ExecuteAsync(CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<SignOutOtherSessions>(ct);
        await identity.RevokeSessionsAsync(userId, ct);
        await session.KeepOnlyThisAsync(userId, ct);
    }
}
