using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Application.Schedule;

[RequiresPermission(Permissions.PlanSchedule)]
public sealed class SavePlanSlot(
    IUnitOfWorkFactory units, IRoleAccessProvider roles, AuthorTermsEmail authorEmail, ReservationTermEmails reservationEmails,
    AccessGuard guard, TimeProvider time)
{
    public async Task<SlotSaveResult> ExecuteAsync(
        int offerId, int? slotId, SlotInput input, SlotSaveOptions options, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<SavePlanSlot>(ct))!;
        var access = await PlanAccess.LoadAsync(units, roles, actor, ct);

        var outcome = SlotSaveResult.Success;
        var result = await units.SerializableAsync(async work =>
        {
            outcome = await SaveAsync(work, access, actor.UserId, offerId, slotId, input, options, ct);
            return outcome.Succeeded ? Result.Success : Result.Fail(outcome.Error!);
        }, ct);

        return result.Succeeded || result.Error == outcome.Error ? outcome : SlotSaveResult.Fail(result.Error!);
    }

    private async Task<SlotSaveResult> SaveAsync(
        IUnitOfWork work, MainEventAccess access, string userId, int offerId, int? slotId, SlotInput input, SlotSaveOptions options,
        CancellationToken ct)
    {
        if (await PlanTarget.FindAsync(work, access, offerId, ct) is not { } target)
        {
            return SlotSaveResult.Fail(AppErrors.NotFound);
        }

        var (offer, edition, mainEvent) = target;
        var slot = slotId is int id ? await work.Slots.FindAsync(offerId, id, ct) : null;
        if (slotId is not null && slot is null)
        {
            return SlotSaveResult.Fail(AppErrors.NotFound);
        }

        if (slot is not null && input.Version != SlotItem.VersionOf(slot))
        {
            return SlotSaveResult.Fail(AppErrors.Concurrency);
        }

        if (slot?.Date != input.Date && !Slot.CanTakePlaceOn(input.Date, time.Today()))
        {
            return SlotSaveResult.Fail(DomainErrors.SlotInPast);
        }

        if (await work.Slots.PlaceAsync(input.LocationId, ct) is not { } place || !place.AvailableIn(edition.Id, slot?.LocationId))
        {
            return SlotSaveResult.Fail(AppErrors.OptionUnavailable);
        }

        var message = Result.Try(() => Slot.NormalizeMessage(options.Message));
        if (!message.Succeeded)
        {
            return SlotSaveResult.Fail(message.Error!);
        }

        var before = slot is null ? ((DateOnly, TimeOnly, TimeOnly, int)?)null : (slot.Date, slot.StartTime, slot.EndTime, slot.LocationId);
        var previousPlace = slot is null ? null : await work.Slots.PlaceNameAsync(slot.LocationId, ct);
        if (slot is not null && slot.Capacity is null && (input.Capacity ?? offer.MaxParticipants) is not null)
        {
            slot.RecountPlaces(await work.Slots.HeldPlacesAsync(slot.Id, ct));
        }

        var term = new SlotTerm(input.Date, input.StartTime, input.EndTime, input.LocationId, input.Capacity, input.AllowedKinds);
        var reserved = slot is null ? ReservationKinds.None : await work.Slots.ReservedKindsAsync(slot.Id, ct);
        var isNew = slot is null;
        var applied = Result.Try(() =>
        {
            if (slot is null)
            {
                slot = Slot.Plan(offer, mainEvent, term);
            }
            else
            {
                slot.Change(offer, mainEvent, term, reserved);
            }
        });
        if (!applied.Succeeded)
        {
            return SlotSaveResult.Fail(applied.Error!);
        }

        var saved = slot!;
        var conflicts = await SlotChecks.ConflictsAsync(work, offer, saved, ct);
        if (conflicts.Count > 0)
        {
            return new SlotSaveResult(AppErrors.SlotConflict, await work.Slots.DescribeAsync(conflicts, ct), null);
        }

        if (!options.AcceptCapacityWarning && saved.ExceedsCapacityOf(place.Capacity))
        {
            return new SlotSaveResult(AppErrors.CapacityExceedsRoom, [], place.Capacity);
        }

        var moved = before is not null && before != (saved.Date, saved.StartTime, saved.EndTime, saved.LocationId);
        var now = time.GetUtcNow();
        if (moved)
        {
            if (!SlotChecks.FitsPaths(saved, await work.Slots.ActivePathsAsync(saved.Id, ct)))
            {
                return SlotSaveResult.Fail(AppErrors.SlotBreaksPath);
            }

            var affected = await work.Slots.AffectedAsync(saved.Id, ct);
            if (affected.Count > 0 && !options.ConfirmMove)
            {
                return new SlotSaveResult(AppErrors.MoveNeedsConfirmation, [], null, affected.Count, affected.Sum(r => r.Places));
            }

            var (date, start, end, _) = before!.Value;
            var previous = new TermLine(date, start, end, previousPlace!, false);
            var place2 = await work.Slots.PlaceNameAsync(saved.LocationId, ct);
            await reservationEmails.QueueMovedAsync(work, saved, offer.Title, place2, previous, affected, options.Message, now, ct);
        }

        if (isNew)
        {
            work.Slots.Add(saved);
        }

        var wasScheduled = offer.Status == OfferStatus.Scheduled;
        var stored = await work.SaveAsync(ct);
        if (!stored.Succeeded)
        {
            return SlotSaveResult.Fail(stored.Error!);
        }

        var scheduled = offer.ScheduleIfComplete(await work.Slots.CountActiveAsync(offerId, ct), userId, now);
        if (scheduled || (wasScheduled && (isNew || moved)))
        {
            await authorEmail.QueueAsync(work, offer, userId, first: scheduled, wasScheduled ? options.Message : null, now, ct);
        }

        stored = await work.SaveAsync(ct);
        return stored.Succeeded ? SlotSaveResult.Success : SlotSaveResult.Fail(stored.Error!);
    }
}