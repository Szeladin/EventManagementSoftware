using UbbEvents.Application.Common;
using UbbEvents.Application.Security;

namespace UbbEvents.Application.Accounts;

[SignedIn]
public sealed class CheckAccountDeletion(AccountDeletionPolicy deletion, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(CancellationToken ct = default) =>
        await deletion.CheckAsync(await guard.SignedInAsync<CheckAccountDeletion>(ct), ct);
}
