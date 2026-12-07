using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Locations;

namespace UbbEvents.Application.Locations;

[RequiresPermission(Permissions.ManageLocations)]
public sealed class SaveRoom(IUnitOfWorkFactory units, AccessGuard guard)
{
    public async Task<Result<int>> ExecuteAsync(RoomInput input, CancellationToken ct = default)
    {
        await guard.EnsureAsync<SaveRoom>(ct);

        await using var work = await units.BeginAsync(ct);
        if (!await work.Buildings.ExistsAsync(input.BuildingId, ct))
        {
            return Result.Fail<int>(AppErrors.NotFound);
        }

        if (await work.Locations.NameTakenInBuildingAsync(input.BuildingId, input.Name.Trim(), input.Id, ct))
        {
            return Result.Fail<int>(AppErrors.DuplicateName);
        }

        Location? room = null;
        if (input.Id is int id)
        {
            room = await work.Locations.FindInBuildingAsync(input.BuildingId, id, ct);
            if (room is null)
            {
                return Result.Fail<int>(AppErrors.NotFound);
            }
        }

        var result = await work.ApplyAsync(
            () =>
            {
                if (room is null)
                {
                    room = Location.CreatePermanent(input.BuildingId, input.Name, input.Capacity);
                    work.Locations.Add(room);
                }
                else
                {
                    room.Update(input.Name, input.Capacity);
                }
            },
            ct);
        return result.Succeeded ? Result.Ok(room!.Id) : Result.Fail<int>(result.Error!);
    }
}
