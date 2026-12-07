using UbbEvents.Application.Security;

namespace UbbEvents.Application.Accounts;

[SignedIn]
public sealed class GetProfile(IAccountIdentity identity, AccessGuard guard)
{
    public async Task<AccountProfile?> ExecuteAsync(CancellationToken ct = default) =>
        await identity.FindAsync(await guard.SignedInAsync<GetProfile>(ct), ct);
}
