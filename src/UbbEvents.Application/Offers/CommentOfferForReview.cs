using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Offers;

[RequiresAnyPermission(Permissions.RecommendOffers, Permissions.DecideOffers)]
public sealed class CommentOfferForReview(
    IUnitOfWorkFactory units,
    IRoleAccessProvider roles,
    IAccountIdentity identity,
    IEmailComposer composer,
    IOfferLinks links,
    ICommentSignals signals,
    AccessGuard guard,
    TimeProvider time)
{
    public async Task<Result> ExecuteAsync(int offerId, string? content, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<CommentOfferForReview>(ct))!;
        var access = await ReviewAccess.LoadAsync(units, roles, actor, ct);

        await using var work = await units.BeginAsync(ct);
        if (await ReviewTarget.FindAsync(work, access, offerId, ct) is not { Offer: var offer })
        {
            return Result.Fail(AppErrors.NotFound);
        }

        var now = time.GetUtcNow();
        var added = Result.Try(() => offer.AddComment(actor.UserId, content, now));
        if (!added.Succeeded)
        {
            return Result.Fail(added.Error!);
        }

        if (offer.AuthorId != actor.UserId)
        {
            var message = await AuthorEmail.ComposeAsync(
                identity, composer, offer.AuthorId, EmailKinds.OfferCommented, links.Offer(offer.Id), [offer.Title],
                added.Value!.Content, ct);
            if (message is not null)
            {
                work.Emails.Enqueue(message, now);
            }
        }

        var result = await work.SaveAsync(ct);
        if (result.Succeeded)
        {
            signals.Notify(offerId);
        }

        return result;
    }
}