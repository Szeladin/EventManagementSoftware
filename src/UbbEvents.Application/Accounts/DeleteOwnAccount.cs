using UbbEvents.Application.Common;
using UbbEvents.Application.Security;

namespace UbbEvents.Application.Accounts;

[SignedIn]
public sealed class DeleteOwnAccount(
    IAccountIdentity identity,
    IAccountDirectory directory,
    AccountDeletionPolicy deletion,
    IAccessChanges changes,
    ISessionSignIn session,
    AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(string password, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<DeleteOwnAccount>(ct);

        await using (await directory.LockAdminChangesAsync(ct))
        {
            var allowed = await deletion.CheckAsync(userId, ct);
            if (!allowed.Succeeded)
            {
                return allowed;
            }

            if (!await identity.CheckPasswordAsync(userId, password, ct))
            {
                return Result.Fail(AppErrors.IncorrectPassword);
            }

            await identity.DeleteAsync(userId, ct);
        }

        changes.NotifyUser(userId, sessionEnded: true);
        await session.SignOutAsync(ct);
        return Result.Success;
    }
}
