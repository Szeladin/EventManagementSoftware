using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Schedule;

[RequiresPermission(Permissions.PlanSchedule)]
public sealed class CancelPlanSlot(
    IUnitOfWorkFactory units, IRoleAccessProvider roles, ReservationTermEmails reservationEmails, AuthorTermsEmail authorEmail,
    AccessGuard guard, TimeProvider time)
{
    public async Task<Result> ExecuteAsync(int offerId, int slotId, string? message, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<CancelPlanSlot>(ct))!;
        var access = await PlanAccess.LoadAsync(units, roles, actor, ct);

        return await units.SerializableAsync(async work =>
        {
            if (await PlanTarget.FindAsync(work, access, offerId, ct) is not { } target
                || await work.Slots.FindAsync(offerId, slotId, ct) is not { } slot)
            {
                return Result.Fail(AppErrors.NotFound);
            }

            var affected = await work.Slots.AffectedAsync(slotId, ct);
            var paths = await work.Slots.ActivePathsAsync(slotId, ct);
            var cancelled = Result.Try(() => slot.Cancel(message));
            if (!cancelled.Succeeded)
            {
                return cancelled;
            }

            var now = time.GetUtcNow();
            var offer = target.Offer;
            var place = await work.Slots.PlaceNameAsync(slot.LocationId, ct);
            await reservationEmails.QueueCancelledAsync(work, slot, offer.Title, place, affected, paths, now, ct);
            var saved = await work.SaveAsync(ct);
            if (!saved.Succeeded || offer.Status != OfferStatus.Scheduled)
            {
                return saved;
            }

            await authorEmail.QueueAsync(work, offer, actor.UserId, first: false, slot.CancellationMessage, now, ct);
            return await work.SaveAsync(ct);
        }, ct);
    }
}