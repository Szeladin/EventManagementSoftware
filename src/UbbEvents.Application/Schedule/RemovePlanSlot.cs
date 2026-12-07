using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Schedule;

[RequiresPermission(Permissions.PlanSchedule)]
public sealed class RemovePlanSlot(
    IUnitOfWorkFactory units, IRoleAccessProvider roles, AuthorTermsEmail authorEmail, AccessGuard guard, TimeProvider time)
{
    public async Task<Result> ExecuteAsync(int offerId, int slotId, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<RemovePlanSlot>(ct))!;
        var access = await PlanAccess.LoadAsync(units, roles, actor, ct);

        return await units.SerializableAsync(async work =>
        {
            if (await PlanTarget.FindAsync(work, access, offerId, ct) is not { } target
                || await work.Slots.FindAsync(offerId, slotId, ct) is not { } slot)
            {
                return Result.Fail(AppErrors.NotFound);
            }

            var history = await work.Slots.WithHistoryAsync([slotId], ct);
            var removable = Result.Try(() => slot.EnsureRemovable(history.Count > 0));
            if (!removable.Succeeded)
            {
                return removable;
            }

            if (await work.Slots.IsInPathAsync(slotId, ct))
            {
                return Result.Fail(DomainErrors.SlotInPath);
            }

            var offer = target.Offer;
            var wasScheduled = offer.Status == OfferStatus.Scheduled;
            work.Slots.Remove(slot);
            var saved = await work.SaveAsync(ct);
            if (!saved.Succeeded || !wasScheduled)
            {
                return saved;
            }

            var now = time.GetUtcNow();
            var active = await work.Slots.CountActiveAsync(offerId, ct);
            var inActivePath = await work.Slots.OfferInActivePathAsync(offerId, ct);
            var unscheduled = Result.Try(() => offer.UnscheduleIfEmpty(active, inActivePath, actor.UserId, now));
            if (!unscheduled.Succeeded)
            {
                return Result.Fail(unscheduled.Error!);
            }

            await authorEmail.QueueAsync(work, offer, actor.UserId, first: false, note: null, now, ct);
            return await work.SaveAsync(ct);
        }, ct);
    }
}