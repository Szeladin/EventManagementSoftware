using System.Globalization;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Audit;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Audit;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Offers;

[RequiresAnyPermission(Permissions.RecommendOffers, Permissions.DecideOffers)]
public sealed class GetOfferForReview(
    IOfferReviewQueries queries, IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard, TimeProvider time)
{
    public async Task<OfferForReview?> ExecuteAsync(int id, bool recordRead = true, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<GetOfferForReview>(ct))!;
        var access = await ReviewAccess.LoadAsync(units, roles, actor, ct);
        if (await queries.GetAsync(id, time.Today(), ct) is not { } review)
        {
            return null;
        }

        var offer = review.Offer;
        var mainEventId = offer.Content.MainEventId;
        if (offer.Status == OfferStatus.Draft || !access.CanView(mainEventId, offer.EditionId, offer.Content.UnitId))
        {
            return null;
        }

        if (recordRead)
        {
            await using var work = await units.BeginAsync(ct);
            work.AuditLog.Add(AuditEntry.Create(
                time.GetUtcNow(), actor.UserId, AuditAction.ReadPersonalData, AuditEntities.Offer, id.ToString(CultureInfo.InvariantCulture),
                AuditChanges.Details(("Kind", "Leaders"))));
            await work.SaveRequiredAsync(ct);
        }

        var isOwn = review.AuthorId == actor.UserId;
        var reviews = !isOwn || access.ReviewsOwn;
        var decides = access.CanDecide(mainEventId) && reviews;
        return new OfferForReview(
            review,
            isOwn,
            ReviewsOwn: isOwn && access.ReviewsOwn,
            CanRecommend: offer.Status == OfferStatus.Submitted && reviews && access.CanRecommend(offer.EditionId, offer.Content.UnitId),
            CanDecide: offer.Status == OfferStatus.Submitted && decides,
            CanDecideChange: offer.PendingChange is not null && !offer.EventEnded && decides,
            CanRemoveImage: offer.Content.ImageId is not null && access.CanDecide(mainEventId),
            CanCancel: offer.Status is OfferStatus.Accepted or OfferStatus.Scheduled && !offer.EventEnded && access.CanDecide(mainEventId));
    }
}