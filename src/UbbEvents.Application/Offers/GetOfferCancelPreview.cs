using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Offers;

[RequiresPermission(Permissions.DecideOffers)]
public sealed class GetOfferCancelPreview(IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard, TimeProvider time)
{
    public async Task<OfferCancelPreview?> ExecuteAsync(int offerId, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<GetOfferCancelPreview>(ct))!;
        var access = await ReviewAccess.LoadAsync(units, roles, actor, ct);

        await using var work = await units.BeginAsync(ct);
        if (await ReviewTarget.FindAsync(work, access, offerId, ct) is not { Offer: var offer } || !access.CanDecide(offer.MainEventId))
        {
            return null;
        }

        var slots = await UpcomingTerms.FindAsync(work, offerId, time.LocalNow(), ct);
        var reservations = new HashSet<long>();
        foreach (var slot in slots)
        {
            reservations.UnionWith((await work.Slots.AffectedAsync(slot.Id, ct)).Select(r => (long)r.Id));
        }

        return new OfferCancelPreview(slots.Count, reservations.Count, await UpcomingTerms.PublishedPathsAsync(work, slots, ct));
    }
}
