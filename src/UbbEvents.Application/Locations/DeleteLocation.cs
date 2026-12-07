using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Locations;

[RequiresPermission(Permissions.ManageLocations)]
public sealed class DeleteLocation(IUnitOfWorkFactory units, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(int id, CancellationToken ct = default)
    {
        await guard.EnsureAsync<DeleteLocation>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Locations.FindPermanentAsync(id, ct) is not { } location)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        work.Locations.Remove(location);
        return await work.SaveAsync(ct);
    }
}
