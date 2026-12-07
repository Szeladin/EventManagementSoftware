using UbbEvents.Application.Common;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Offers;

[SignedIn]
public sealed class GetMyOffer(IOfferQueries queries, AccessGuard guard, TimeProvider time)
{
    public async Task<MyOffer?> ExecuteAsync(int id, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<GetMyOffer>(ct);
        if (await queries.GetMineAsync(id, userId, time.Today(), ct) is not { } offer)
        {
            return null;
        }

        var canSubmit = offer.CanSubmit && (offer.Status != OfferStatus.Draft || offer.SubmissionOpen);
        var canRevise = offer.AcceptsChangeRequests && !offer.EventEnded;
        return new MyOffer(
            offer,
            offer.IsEditable,
            canSubmit,
            offer.Status == OfferStatus.Draft || offer.CanWithdraw,
            canRevise,
            canRevise && offer.PendingChange is not null);
    }
}