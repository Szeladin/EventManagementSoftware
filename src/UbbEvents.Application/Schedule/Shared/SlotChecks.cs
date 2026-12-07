using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Application.Schedule;

internal static class SlotChecks
{
    public static async Task<IReadOnlyList<SlotConflict>> ConflictsAsync(IUnitOfWork work, Offer offer, Slot slot, CancellationToken ct)
    {
        var candidate = new PlannedSlot(
            slot.Id, offer.Id, slot.LocationId, slot.Date, slot.StartTime, slot.EndTime, [.. offer.Leaders.Select(l => l.Email)]);
        var others = await work.Slots.OverlappingAsync(slot.Date, slot.StartTime, slot.EndTime, slot.Id, ct);
        return SlotConflicts.Find(candidate, others);
    }

    public static bool FitsPaths(Slot slot, IReadOnlyList<PathWithTerms> paths) => FitsPaths([slot], paths);

    public static bool FitsPaths(IReadOnlyCollection<Slot> slots, IReadOnlyList<PathWithTerms> paths)
    {
        var changed = slots.ToDictionary(s => s.Id);
        return paths.All(entry => Result.Try(() => entry.Path.EnsureFits(
            [.. entry.Terms.Select(t => changed.TryGetValue(t.SlotId, out var slot) ? PathTerm.From(slot, t.MainEventId) : t)])).Succeeded);
    }
}