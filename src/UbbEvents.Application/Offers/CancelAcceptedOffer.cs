using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Schedule;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Offers;

[RequiresPermission(Permissions.DecideOffers)]
public sealed class CancelAcceptedOffer(
    IUnitOfWorkFactory units,
    IRoleAccessProvider roles,
    IAccountIdentity identity,
    IEmailComposer composer,
    IOfferLinks links,
    ReservationTermEmails reservationEmails,
    AccessGuard guard,
    TimeProvider time)
{
    public async Task<Result> ExecuteAsync(OfferCancelInput input, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<CancelAcceptedOffer>(ct))!;
        var access = await ReviewAccess.LoadAsync(units, roles, actor, ct);

        return await units.SerializableAsync(async work =>
        {
            if (await ReviewTarget.FindAsync(work, access, input.OfferId, ct) is not { } target)
            {
                return Result.Fail(AppErrors.NotFound);
            }

            var (offer, edition) = target;
            if (!access.CanDecide(offer.MainEventId))
            {
                return Result.Fail(AppErrors.OutsideScope);
            }

            if (edition.MainEvents.First(m => m.Id == offer.MainEventId).EndDate < time.Today())
            {
                return Result.Fail(AppErrors.OfferEventEnded);
            }

            if (!work.Offers.TrySetVersion(offer, input.RowVersion))
            {
                return Result.Fail(AppErrors.Concurrency);
            }

            var slots = await UpcomingTerms.FindAsync(work, offer.Id, time.LocalNow(), ct);
            if (await work.Slots.InPublishedPathAsync([.. slots.Select(s => s.Id)], ct))
            {
                return Result.Fail(AppErrors.CancelledOfferInPath);
            }

            var now = time.GetUtcNow();
            var pending = await work.Offers.FindPendingChangeAsync(offer.Id, ct);
            var history = await work.Slots.WithHistoryAsync([.. slots.Select(s => s.Id)], ct);
            var kept = slots.Where(s => history.Contains(s.Id)).ToList();
            var cancelled = Result.Try(() =>
            {
                offer.CancelByOrganizer(input.Reason, actor.UserId, now);
                pending?.Withdraw(now);
                kept.ForEach(s => s.Cancel(input.Message));
            });
            if (!cancelled.Succeeded)
            {
                return cancelled;
            }

            foreach (var slot in kept)
            {
                var affected = await work.Slots.AffectedAsync(slot.Id, ct);
                var paths = await work.Slots.ActivePathsAsync(slot.Id, ct);
                var place = await work.Slots.PlaceNameAsync(slot.LocationId, ct);
                await reservationEmails.QueueCancelledAsync(work, slot, offer.Title, place, affected, paths, now, ct);
            }

            await work.Slots.RemoveAllAsync([.. slots.Except(kept)], ct);
            await NotifyAuthorAsync(work, offer, actor.UserId, input.Reason!.Trim(), now, ct);
            return await work.SaveAsync(ct);
        }, ct);
    }

    private async Task NotifyAuthorAsync(
        IUnitOfWork work, Offer offer, string actorId, string reason, DateTimeOffset now, CancellationToken ct)
    {
        if (offer.AuthorId == actorId)
        {
            return;
        }

        var message = await AuthorEmail.ComposeAsync(
            identity, composer, offer.AuthorId, EmailKinds.OfferCancelled, links.Offer(offer.Id), [offer.Title], reason, ct);
        if (message is not null)
        {
            work.Emails.Enqueue(message, now);
        }
    }
}
