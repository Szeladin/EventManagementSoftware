using UbbEvents.Application.Common;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Security;

namespace UbbEvents.Application.Programme;

[Anonymous]
public sealed class GetProgram(IProgramQueries queries, TimeProvider time)
{
    public async Task<ProgramPage?> ExecuteAsync(int editionId, ProgramFilter filter, CancellationToken ct = default)
    {
        if (await queries.GetAsync(editionId, time.Today(), ct) is not { } source)
        {
            return null;
        }

        var selected = source.MainEvents.Any(m => m.Id == filter.MainEventId) ? filter.MainEventId : null;
        var terms = source.Terms.Where(t => selected is null || t.MainEventId == selected).ToList();
        var paths = source.Paths.Where(p => selected is null || p.MainEventId == selected);

        return new ProgramPage(
            source.Edition,
            source.MainEvents,
            selected,
            source.DescriptionPl,
            source.DescriptionEn,
            source.StartDate,
            source.EndDate,
            [.. terms.Select(t => t.Date).Distinct().Order()],
            Used(source.Units, terms, t => t.UnitId),
            Used(source.ScienceFields, terms, t => t.ScienceFieldId),
            Used(source.ActivityTypes, terms, t => t.ActivityTypeId),
            Used(source.TargetGroups, terms, t => t.TargetGroupId),
            terms.Count > 0,
            terms.Any(t => t.AcceptsReservations),
            source.Registration,
            source.RegistrationOpensOn,
            source.RegistrationClosesOn,
            ProgramNarrowing.Terms(terms, filter),
            ProgramNarrowing.Paths(paths, terms, filter),
            source.MainEvents.FirstOrDefault(m => m.Id == selected)?.ImageId ?? source.ImageId,
            new ProgramStats(
                terms.Select(t => t.OfferId).Distinct().Count(),
                terms.Where(t => t.HasFreePlaces).Sum(t => t.FreePlaces)),
            time.LocalNow());
    }

    private static IReadOnlyList<NamedOption> Used(
        IReadOnlyList<NamedOption> options, List<ProgramTerm> terms, Func<ProgramTerm, int?> id)
    {
        var used = terms.Select(id).OfType<int>().ToHashSet();
        return [.. options.Where(o => used.Contains(o.Id))];
    }
}