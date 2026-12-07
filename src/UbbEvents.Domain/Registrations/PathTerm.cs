using UbbEvents.Domain.Schedule;

namespace UbbEvents.Domain.Registrations;

public sealed record PathTerm(
    int SlotId, int MainEventId, DateOnly Date, TimeOnly StartTime, TimeOnly EndTime, int? Capacity, int ReservedPlaces,
    bool IsCancelled)
{
    public static PathTerm From(Slot slot, int mainEventId) => new(
        slot.Id, mainEventId, slot.Date, slot.StartTime, slot.EndTime, slot.Capacity, slot.ReservedPlaces, slot.IsCancelled);

    public bool CountsPlaces => Capacity is not null && !IsCancelled;
}

public static class PathAvailability
{
    public static int? FreePlaces(EducationPath path, IEnumerable<PathTerm> terms)
    {
        var limits = terms
            .Where(t => t.CountsPlaces)
            .Select(t => (int?)Math.Max(0, t.Capacity!.Value - t.ReservedPlaces))
            .Append(path.OwnFreePlaces)
            .Where(free => free is not null)
            .ToList();
        return limits.Count == 0 ? null : limits.Min();
    }
}