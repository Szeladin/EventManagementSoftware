using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Persistence;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Offers;

public sealed class OfferDecisions(IAccountIdentity identity, IEmailComposer composer, IOfferLinks links, TimeProvider time)
{
    public async Task<Result> DecideAsync(
        IUnitOfWork work,
        OfferReviewAccess access,
        string userId,
        int offerId,
        OfferDecision decision,
        string? note,
        Func<Offer, bool> sameVersion,
        CancellationToken ct)
    {
        if (await ReviewTarget.FindAsync(work, access, offerId, ct) is not { } target)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        var (offer, edition) = target;
        if (!access.CanDecide(offer.MainEventId))
        {
            return Result.Fail(AppErrors.OutsideScope);
        }

        if (!edition.AcceptsDecisions(time.Today()))
        {
            return Result.Fail(AppErrors.ApprovalWindowClosed);
        }

        if (!sameVersion(offer))
        {
            return Result.Fail(AppErrors.Concurrency);
        }

        var now = time.GetUtcNow();
        var decided = Result.Try(() => offer.Decide(decision, note, userId, now, access.ReviewsOwn));
        if (!decided.Succeeded)
        {
            return decided;
        }

        if (offer.AuthorId == userId)
        {
            return Result.Success;
        }

        var kind = decision switch
        {
            OfferDecision.Accept => EmailKinds.OfferAccepted,
            OfferDecision.Reject => EmailKinds.OfferRejected,
            _ => EmailKinds.OfferReturned,
        };
        var message = await AuthorEmail.ComposeAsync(
            identity, composer, offer.AuthorId, kind, links.Offer(offer.Id), [offer.Title], offer.DecisionNote, ct);
        if (message is not null)
        {
            work.Emails.Enqueue(message, now);
        }

        return Result.Success;
    }
}