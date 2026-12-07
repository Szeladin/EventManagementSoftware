using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Locations;

[RequiresPermission(Permissions.ManageLocations)]
public sealed class SetLocationActive(IUnitOfWorkFactory units, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(int id, bool active, CancellationToken ct = default)
    {
        await guard.EnsureAsync<SetLocationActive>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Locations.FindPermanentAsync(id, ct) is not { } location)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        location.SetActive(active);
        return await work.SaveAsync(ct);
    }
}
