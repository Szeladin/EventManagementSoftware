namespace UbbEvents.Domain.Schedule;

public enum SlotConflictKind
{
    Location = 0,
    Leader = 1,
}

public sealed record PlannedSlot(
    int SlotId, int OfferId, int LocationId, DateOnly Date, TimeOnly StartTime, TimeOnly EndTime,
    IReadOnlyCollection<string> LeaderEmails);

public sealed record SlotConflict(SlotConflictKind Kind, PlannedSlot Other, string? LeaderEmail);

public sealed record TermConflict(PlannedSlot Term, SlotConflict Conflict);

public static class SlotConflicts
{
    public static IReadOnlyList<SlotConflict> Find(PlannedSlot candidate, IEnumerable<PlannedSlot> others)
    {
        var conflicts = new List<SlotConflict>();
        foreach (var other in others)
        {
            if (other.SlotId == candidate.SlotId && candidate.SlotId != 0)
            {
                continue;
            }

            var overlaps = other.Date == candidate.Date
                && other.StartTime < candidate.EndTime
                && candidate.StartTime < other.EndTime;
            if (!overlaps)
            {
                continue;
            }

            if (other.LocationId == candidate.LocationId)
            {
                conflicts.Add(new SlotConflict(SlotConflictKind.Location, other, null));
            }

            var shared = candidate.LeaderEmails.FirstOrDefault(
                email => other.LeaderEmails.Contains(email, StringComparer.OrdinalIgnoreCase));
            if (shared is not null)
            {
                conflicts.Add(new SlotConflict(SlotConflictKind.Leader, other, shared));
            }
        }

        return conflicts;
    }

    public static IReadOnlyList<TermConflict> FindAmong(IReadOnlyList<PlannedSlot> terms, IReadOnlyCollection<PlannedSlot> others)
    {
        var found = new List<TermConflict>();
        for (var i = 0; i < terms.Count; i++)
        {
            var term = terms[i];
            found.AddRange(Find(term, others.Concat(terms.Skip(i + 1))).Select(c => new TermConflict(term, c)));
        }

        return found;
    }
}