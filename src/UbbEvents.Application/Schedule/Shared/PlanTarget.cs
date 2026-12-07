using UbbEvents.Application.Persistence;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Schedule;

internal sealed record PlannedOffer(Offer Offer, Edition Edition, MainEvent MainEvent);

internal static class PlanTarget
{
    public static async Task<PlannedOffer?> FindAsync(IUnitOfWork work, MainEventAccess access, int offerId, CancellationToken ct)
    {
        if (await work.Offers.FindAsync(offerId, ct) is not { IsPlannable: true } offer
            || !access.Covers(offer.MainEventId)
            || await work.Editions.FindByMainEventAsync(offer.MainEventId, ct) is not { } edition)
        {
            return null;
        }

        return new PlannedOffer(offer, edition, edition.MainEvents.Single(m => m.Id == offer.MainEventId));
    }
}