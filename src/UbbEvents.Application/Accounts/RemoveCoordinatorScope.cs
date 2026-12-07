using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;

namespace UbbEvents.Application.Accounts;

[RequiresAdmin]
public sealed class RemoveCoordinatorScope(IUnitOfWorkFactory units, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(string userId, int scopeId, CancellationToken ct = default)
    {
        await guard.EnsureAsync<RemoveCoordinatorScope>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Scopes.FindAsync(userId, scopeId, ct) is not { } scope)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        work.Scopes.Remove(scope);
        return await work.SaveAsync(ct);
    }
}