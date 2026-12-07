using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Editions;

[RequiresPermission(Permissions.ManageEditions)]
public sealed class DeleteTemporaryLocation(IUnitOfWorkFactory units, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(int editionId, int id, CancellationToken ct = default)
    {
        await guard.EnsureAsync<DeleteTemporaryLocation>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Locations.FindTemporaryAsync(editionId, id, ct) is not { } location)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        work.Locations.Remove(location);
        return await work.SaveAsync(ct);
    }
}