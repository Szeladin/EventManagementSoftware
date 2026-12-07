using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Schedule;

[RequiresPermission(Permissions.PlanSchedule)]
public sealed class RestorePlanSlot(
    IUnitOfWorkFactory units, IRoleAccessProvider roles, AuthorTermsEmail authorEmail, AccessGuard guard, TimeProvider time)
{
    public async Task<Result> ExecuteAsync(int offerId, int slotId, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<RestorePlanSlot>(ct))!;
        var access = await PlanAccess.LoadAsync(units, roles, actor, ct);

        return await units.SerializableAsync(async work =>
        {
            if (await PlanTarget.FindAsync(work, access, offerId, ct) is not { } target
                || await work.Slots.FindAsync(offerId, slotId, ct) is not { } slot)
            {
                return Result.Fail(AppErrors.NotFound);
            }

            if (await work.Slots.PlaceAsync(slot.LocationId, ct) is not { } place || !place.AvailableIn(target.Edition.Id, null))
            {
                return Result.Fail(AppErrors.OptionUnavailable);
            }

            var offer = target.Offer;
            var restored = Result.Try(() =>
            {
                slot.Restore(time.Today());
                slot.ApplyDuration(offer.DurationMinutes);
            });
            if (!restored.Succeeded)
            {
                return restored;
            }

            if ((await SlotChecks.ConflictsAsync(work, offer, slot, ct)).Count > 0)
            {
                return Result.Fail(AppErrors.SlotConflict);
            }

            if (!SlotChecks.FitsPaths(slot, await work.Slots.ActivePathsAsync(slotId, ct)))
            {
                return Result.Fail(AppErrors.SlotBreaksPath);
            }

            var held = await work.Slots.HeldPlacesAsync(slotId, ct);
            var counted = Result.Try(() => slot.RecountPlaces(held));
            if (!counted.Succeeded)
            {
                return counted;
            }

            var wasScheduled = offer.Status == OfferStatus.Scheduled;
            var saved = await work.SaveAsync(ct);
            if (!saved.Succeeded)
            {
                return saved;
            }

            var now = time.GetUtcNow();
            var scheduled = offer.ScheduleIfComplete(await work.Slots.CountActiveAsync(offerId, ct), actor.UserId, now);
            if (scheduled || wasScheduled)
            {
                await authorEmail.QueueAsync(work, offer, actor.UserId, first: scheduled, note: null, now, ct);
            }

            return await work.SaveAsync(ct);
        }, ct);
    }
}