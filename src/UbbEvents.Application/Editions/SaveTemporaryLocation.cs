using UbbEvents.Application.Common;
using UbbEvents.Application.Locations;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Locations;

namespace UbbEvents.Application.Editions;

[RequiresPermission(Permissions.ManageEditions)]
public sealed class SaveTemporaryLocation(IUnitOfWorkFactory units, AccessGuard guard)
{
    public async Task<Result<int>> ExecuteAsync(TemporaryLocationInput input, CancellationToken ct = default)
    {
        await guard.EnsureAsync<SaveTemporaryLocation>(ct);

        await using var work = await units.BeginAsync(ct);
        if (!await work.Editions.ExistsAsync(input.EditionId, ct))
        {
            return Result.Fail<int>(AppErrors.NotFound);
        }

        if (await work.Locations.NameTakenInEditionAsync(input.EditionId, input.Name.Trim(), input.Id, ct))
        {
            return Result.Fail<int>(AppErrors.DuplicateName);
        }

        Location? location = null;
        if (input.Id is int id)
        {
            location = await work.Locations.FindTemporaryAsync(input.EditionId, id, ct);
            if (location is null)
            {
                return Result.Fail<int>(AppErrors.NotFound);
            }
        }

        var result = await work.ApplyAsync(
            () =>
            {
                if (location is null)
                {
                    location = Location.CreateTemporary(input.EditionId, input.Name, input.Capacity);
                    work.Locations.Add(location);
                }
                else
                {
                    location.Update(input.Name, input.Capacity);
                }
            },
            ct);
        return result.Succeeded ? Result.Ok(location!.Id) : Result.Fail<int>(result.Error!);
    }
}