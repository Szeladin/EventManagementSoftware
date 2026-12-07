namespace UbbEvents.Application.Programme;

public static class ProgramNarrowing
{
    public static IReadOnlyList<ProgramTerm> Terms(IEnumerable<ProgramTerm> terms, ProgramFilter filter) =>
        [.. terms.Where(t =>
            (filter.Day is null || t.Date == filter.Day)
            && Matches(t, filter)
            && Contains(filter.Search, t.Title, t.LocationName, t.BuildingName)
            && filter.Scope switch
            {
                ProgramScope.OpenAccess => t.IsOpenAccess,
                ProgramScope.FreePlaces => t.HasFreePlaces,
                _ => true,
            })];

    public static IReadOnlyList<ProgramPath> Paths(IEnumerable<ProgramPath> paths, IEnumerable<ProgramTerm> terms, ProgramFilter filter)
    {
        if (filter.Scope == ProgramScope.OpenAccess)
        {
            return [];
        }

        var matching = terms.Where(t => !t.IsCancelled && Matches(t, filter)).ToDictionary(t => t.SlotId);
        var narrowed = filter.UnitId is not null || filter.ScienceFieldId is not null
            || filter.ActivityTypeId is not null || filter.TargetGroupId is not null;
        return [.. paths.Where(p =>
            (filter.Day is null || p.Date == filter.Day)
            && (filter.Scope != ProgramScope.FreePlaces || p.HasFreePlaces)
            && (!narrowed || p.SlotIds.Any(matching.ContainsKey))
            && (Contains(filter.Search, p.NamePl, p.NameEn, p.MeetingPoint)
                || p.SlotIds.Any(id => matching.TryGetValue(id, out var t) && Contains(filter.Search, t.Title, t.LocationName, t.BuildingName))))];
    }

    private static bool Matches(ProgramTerm term, ProgramFilter filter) =>
        (filter.UnitId is null || term.UnitId == filter.UnitId)
        && (filter.ScienceFieldId is null || term.ScienceFieldId == filter.ScienceFieldId)
        && (filter.ActivityTypeId is null || term.ActivityTypeId == filter.ActivityTypeId)
        && (filter.TargetGroupId is null || term.TargetGroupId == filter.TargetGroupId);

    private static bool Contains(string? search, params string?[] values)
    {
        var text = search?.Trim();
        return string.IsNullOrEmpty(text)
            || values.Any(v => v is not null && v.Contains(text, StringComparison.CurrentCultureIgnoreCase));
    }
}
