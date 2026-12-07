using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Locations;

namespace UbbEvents.Application.Locations;

[RequiresPermission(Permissions.ManageLocations)]
public sealed class SaveBuilding(IUnitOfWorkFactory units, AccessGuard guard)
{
    public async Task<Result<int>> ExecuteAsync(BuildingInput input, CancellationToken ct = default)
    {
        await guard.EnsureAsync<SaveBuilding>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Buildings.NameTakenAsync(input.Name.Trim(), input.Id, ct))
        {
            return Result.Fail<int>(AppErrors.DuplicateName);
        }

        Building? building = null;
        if (input.Id is int id)
        {
            building = await work.Buildings.FindAsync(id, ct);
            if (building is null)
            {
                return Result.Fail<int>(AppErrors.NotFound);
            }
        }

        var result = await work.ApplyAsync(
            () =>
            {
                if (building is null)
                {
                    building = Building.Create(input.Name, input.Address);
                    work.Buildings.Add(building);
                }
                else
                {
                    building.Update(input.Name, input.Address);
                }
            },
            ct);
        return result.Succeeded ? Result.Ok(building!.Id) : Result.Fail<int>(result.Error!);
    }
}
