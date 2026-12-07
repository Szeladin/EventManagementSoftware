using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Offers;

[RequiresPermission(Permissions.DecideOffers)]
public sealed class RemoveOfferImage(
    IUnitOfWorkFactory units,
    IRoleAccessProvider roles,
    IAccountIdentity identity,
    IEmailComposer composer,
    IOfferLinks links,
    AccessGuard guard,
    TimeProvider time)
{
    public async Task<Result> ExecuteAsync(ImageRemovalInput input, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<RemoveOfferImage>(ct))!;
        var access = await ReviewAccess.LoadAsync(units, roles, actor, ct);

        await using var work = await units.BeginAsync(ct);
        if (await ReviewTarget.FindAsync(work, access, input.OfferId, ct) is not { Offer: var offer })
        {
            return Result.Fail(AppErrors.NotFound);
        }

        if (!access.CanDecide(offer.MainEventId))
        {
            return Result.Fail(AppErrors.OutsideScope);
        }

        var image = offer.ImageId is Guid current ? await work.Images.FindAsync(current, ct) : null;
        var pending = await work.Offers.FindPendingChangeAsync(offer.Id, ct);
        var now = time.GetUtcNow();
        var removed = Result.Try(() =>
        {
            var imageId = offer.RemoveImage(input.Reason, actor.UserId, now);
            image?.Remove(actor.UserId, input.Reason, now);
            if (pending is not null && pending.Proposed.ImageId == imageId)
            {
                pending.Replace(pending.Proposed with { ImageId = null }, now);
            }
        });
        if (!removed.Succeeded)
        {
            return removed;
        }

        var message = offer.AuthorId == actor.UserId ? null : await AuthorEmail.ComposeAsync(
            identity, composer, offer.AuthorId, EmailKinds.OfferImageRemoved, links.Offer(offer.Id), [offer.Title],
            input.Reason?.Trim(), ct);
        if (message is not null)
        {
            work.Emails.Enqueue(message, now);
        }

        return await work.SaveAsync(ct);
    }
}