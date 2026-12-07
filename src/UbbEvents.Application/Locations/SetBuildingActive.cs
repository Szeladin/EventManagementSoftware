using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Locations;

[RequiresPermission(Permissions.ManageLocations)]
public sealed class SetBuildingActive(IUnitOfWorkFactory units, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(int id, bool active, CancellationToken ct = default)
    {
        await guard.EnsureAsync<SetBuildingActive>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Buildings.FindAsync(id, ct) is not { } building)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        building.SetActive(active);
        return await work.SaveAsync(ct);
    }
}
