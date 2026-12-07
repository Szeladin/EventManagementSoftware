using UbbEvents.Application.Persistence;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Offers;

internal sealed record ReviewedOffer(Offer Offer, Edition Edition);

internal static class ReviewTarget
{
    public static async Task<ReviewedOffer?> FindAsync(IUnitOfWork work, OfferReviewAccess access, int offerId, CancellationToken ct)
    {
        if (await work.Offers.FindAsync(offerId, ct) is not { } offer
            || offer.Status == OfferStatus.Draft
            || await work.Editions.FindByMainEventAsync(offer.MainEventId, ct) is not { } edition)
        {
            return null;
        }

        return access.CanView(offer.MainEventId, edition.Id, offer.UnitId) ? new ReviewedOffer(offer, edition) : null;
    }
}