using UbbEvents.Application.Common;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Persistence;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Application.Schedule;

public sealed class OfferTermsUpdater(ReservationTermEmails emails, TimeProvider time)
{
    public async Task<IReadOnlyList<ChangeBlock>> ApplyAsync(
        IUnitOfWork work, Offer offer, IReadOnlyCollection<string> fields, DateTimeOffset now, CancellationToken ct)
    {
        var durationChanged = fields.Contains(OfferFields.DurationMinutes);
        if (!durationChanged && !fields.Contains(OfferFields.Leaders))
        {
            return [];
        }

        var today = time.Today();
        var slots = (await work.Slots.ForOfferAsync(offer.Id, ct)).Where(s => !s.IsCancelled && s.Date >= today).ToList();
        if (slots.Count == 0)
        {
            return [];
        }

        var blocks = new List<ChangeBlock>();
        var moved = new List<(Slot Slot, TimeOnly PreviousEnd)>();
        if (durationChanged)
        {
            foreach (var slot in slots)
            {
                var previousEnd = slot.EndTime;
                if (!Result.Try(() => slot.ApplyDuration(offer.DurationMinutes)).Succeeded)
                {
                    blocks.Add(new ChangeBlock(ChangeBlockKind.TimeRange, slot.Date, slot.StartTime, previousEnd));
                }
                else if (slot.EndTime != previousEnd)
                {
                    moved.Add((slot, previousEnd));
                }
            }
        }

        blocks.AddRange(await ConflictBlocksAsync(work, offer, slots, ct));
        if (durationChanged)
        {
            blocks.AddRange(await PathBlocksAsync(work, slots, ct));
        }

        if (blocks.Count > 0)
        {
            return blocks;
        }

        foreach (var (slot, previousEnd) in moved)
        {
            var place = await work.Slots.PlaceNameAsync(slot.LocationId, ct);
            var previous = new TermLine(slot.Date, slot.StartTime, previousEnd, place, false);
            var affected = await work.Slots.AffectedAsync(slot.Id, ct);
            await emails.QueueMovedAsync(work, slot, offer.Title, place, previous, affected, null, now, ct);
        }

        return [];
    }

    private static async Task<IReadOnlyList<ChangeBlock>> ConflictBlocksAsync(
        IUnitOfWork work, Offer offer, List<Slot> slots, CancellationToken ct)
    {
        IReadOnlyCollection<string> emails = [.. offer.Leaders.Select(l => l.Email)];
        var others = await work.Slots.OnDaysAsync([.. slots.Select(s => s.Date).Distinct()], offer.Id, ct);
        var found = SlotConflicts.FindAmong(
            [.. slots.Select(s => new PlannedSlot(s.Id, s.OfferId, s.LocationId, s.Date, s.StartTime, s.EndTime, emails))],
            others);
        if (found.Count == 0)
        {
            return [];
        }

        var described = await work.Slots.DescribeAsync([.. found.Select(c => c.Conflict)], ct);
        return [.. found.Zip(described, (conflict, item) => new ChangeBlock(
            conflict.Conflict.Kind == SlotConflictKind.Location ? ChangeBlockKind.Location : ChangeBlockKind.Leader,
            conflict.Term.Date,
            conflict.Term.StartTime,
            conflict.Term.EndTime,
            conflict.Conflict.Other.OfferId == offer.Id ? offer.Title : item.OfferTitle,
            item.StartTime,
            item.EndTime,
            item.LeaderName ?? LeaderName(offer, conflict.Conflict.LeaderEmail),
            item.LocationName))];
    }

    private static async Task<IReadOnlyList<ChangeBlock>> PathBlocksAsync(IUnitOfWork work, List<Slot> slots, CancellationToken ct)
    {
        var blocks = new List<ChangeBlock>();
        var checkedPaths = new HashSet<int>();
        foreach (var slot in slots)
        {
            foreach (var entry in await work.Slots.ActivePathsAsync(slot.Id, ct))
            {
                if (checkedPaths.Add(entry.Path.Id) && !SlotChecks.FitsPaths(slots, [entry]))
                {
                    blocks.Add(new ChangeBlock(ChangeBlockKind.Path, slot.Date, slot.StartTime, slot.EndTime, entry.Path.NamePl));
                }
            }
        }

        return blocks;
    }

    private static string? LeaderName(Offer offer, string? email) => offer.Leaders
        .Where(l => string.Equals(l.Email, email, StringComparison.OrdinalIgnoreCase))
        .Select(l => $"{l.FirstName} {l.LastName}")
        .FirstOrDefault();
}