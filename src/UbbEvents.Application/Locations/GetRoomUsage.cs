using UbbEvents.Application.Accounts;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Locations;

[RequiresPermission(Permissions.ManageLocations)]
public sealed class GetRoomUsage(IOfferReviewQueries queries, IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard)
{
    public async Task<OfferUsage?> ExecuteAsync(int id, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<GetRoomUsage>(ct))!;
        await using (var work = await units.BeginAsync(ct))
        {
            if (await work.Locations.FindPermanentAsync(id, ct) is null)
            {
                return null;
            }
        }

        var access = await ReviewAccess.LoadAsync(units, roles, actor, ct);
        return await queries.UsageAsync(access, actor.UserId, UsageTarget.Location(id), ct);
    }
}
