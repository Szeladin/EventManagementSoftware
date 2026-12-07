using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Accounts;

public sealed record SetAccountBlockedInput(string UserId, bool Blocked);

[RequiresAdmin]
public sealed class SetAccountBlocked(
    IAccountDirectory directory, IAccountIdentity identity, IUnitOfWorkFactory units, IAccessChanges changes, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(SetAccountBlockedInput input, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<SetAccountBlocked>(ct))!;

        await using var adminLock = await directory.LockAdminChangesAsync(ct);
        await using var work = await units.BeginAsync(ct);
        if (await directory.GetAsync(input.UserId, ct) is not { } listed || await work.Accounts.FindAsync(input.UserId, ct) is not { } account)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        if (input.Blocked)
        {
            var isAdmin = listed.Roles.Any(name => BuiltInRoles.Is(name, BuiltInRoles.Admin));
            var anotherAdmin = await directory.AnotherActiveAdminExistsAsync(input.UserId, ct);
            var allowed = Result.Try(() => account.Block(actor.UserId, isAdmin, anotherAdmin));
            if (!allowed.Succeeded)
            {
                return allowed;
            }
        }
        else
        {
            account.Unblock();
        }

        var result = await work.SaveAsync(ct);
        if (result.Succeeded)
        {
            await identity.RevokeSessionsAsync(input.UserId, ct);
            changes.NotifyUser(input.UserId, sessionEnded: input.Blocked);
        }

        return result;
    }
}
