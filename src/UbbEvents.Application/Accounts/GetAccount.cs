using UbbEvents.Application.Audit;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Audit;

namespace UbbEvents.Application.Accounts;

[RequiresAdmin]
public sealed class GetAccount(IAccountDirectory directory, IUnitOfWorkFactory units, AccessGuard guard, TimeProvider time)
{
    public async Task<AccountListItem?> ExecuteAsync(string userId, bool recordRead = true, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<GetAccount>(ct))!;
        if (await directory.GetAsync(userId, ct) is not { } account)
        {
            return null;
        }

        if (recordRead)
        {
            await using var work = await units.BeginAsync(ct);
            work.AuditLog.Add(AuditEntry.Create(
                time.GetUtcNow(), actor.UserId, AuditAction.ReadPersonalData, AuditEntities.Account, userId));
            await work.SaveRequiredAsync(ct);
        }

        return account;
    }
}
