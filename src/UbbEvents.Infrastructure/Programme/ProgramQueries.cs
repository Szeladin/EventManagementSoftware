using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Programme;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Programme;

public sealed class ProgramQueries(IDbContextFactory<AppDbContext> factory) : IProgramQueries
{
    public async Task<ProgramSource?> GetAsync(int editionId, DateOnly today, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var edition = await db.Editions.AsNoTracking()
            .Include(e => e.MainEvents)
            .Include(e => e.TimeWindows)
            .AsSplitQuery()
            .FirstOrDefaultAsync(e => e.Id == editionId, ct);
        if (edition is null || !edition.IsPublicOn(today))
        {
            return null;
        }

        var eventIds = edition.MainEvents.Select(m => m.Id).ToList();
        var offers = InProgram(db).Where(o => eventIds.Contains(o.MainEventId));
        var window = edition.Window(TimeWindowKind.Registration);

        return new ProgramSource(
            new NamedOption(edition.Id, edition.NamePl, edition.NameEn),
            [.. edition.MainEvents.OrderBy(m => m.StartDate).ThenBy(m => m.NamePl)
                .Select(m => new ProgramEvent(m.Id, m.NamePl, m.NameEn, m.ImageId))],
            edition.DescriptionPl,
            edition.DescriptionEn,
            edition.StartDate,
            edition.EndDate,
            edition.ImageId,
            edition.WindowState(TimeWindowKind.Registration, today),
            window?.OpensOn,
            window?.ClosesOn,
            await OptionsAsync(db.Units.Where(e => offers.Any(o => o.UnitId == e.Id)), ct),
            await OptionsAsync(db.ScienceFields.Where(e => offers.Any(o => o.ScienceFieldId == e.Id)), ct),
            await OptionsAsync(db.ActivityTypes.Where(e => offers.Any(o => o.ActivityTypeId == e.Id)), ct),
            await OptionsAsync(db.TargetGroups.Where(e => offers.Any(o => o.TargetGroupId == e.Id)), ct),
            await TermsAsync(db, offers, ct),
            await PathsAsync(db, eventIds, ct));
    }

    public async Task<ProgramActivity?> ActivityAsync(int offerId, DateOnly today, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var offer = await InProgram(db).Include(o => o.Leaders).FirstOrDefaultAsync(o => o.Id == offerId, ct);
        if (offer is null)
        {
            return null;
        }

        var edition = await db.Editions.AsNoTracking()
            .Include(e => e.MainEvents)
            .Include(e => e.TimeWindows)
            .AsSplitQuery()
            .FirstAsync(e => e.MainEvents.Any(m => m.Id == offer.MainEventId), ct);
        if (!edition.IsPublicOn(today))
        {
            return null;
        }

        var mainEvent = edition.MainEvents.First(m => m.Id == offer.MainEventId);
        var window = edition.Window(TimeWindowKind.Registration);
        var terms = await TermsAsync(db, InProgram(db).Where(o => o.Id == offerId), ct);
        var waiting = await db.WaitlistEntries.AsNoTracking()
            .Where(e => e.Status == WaitlistStatus.Waiting && db.Slots.Any(s => s.Id == e.SlotId && s.OfferId == offerId))
            .GroupBy(e => e.SlotId)
            .Select(g => new { SlotId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.SlotId, g => g.Count, ct);
        var slotIds = terms.Select(t => t.SlotId).ToList();
        var inPaths = await (
            from link in db.Set<PathSlot>().AsNoTracking()
            join path in db.Paths on link.PathId equals path.Id
            where slotIds.Contains(link.SlotId) && path.IsPublished && path.Status == PathStatus.Active
            select new { link.SlotId, path.Id, path.NamePl, path.NameEn })
            .ToListAsync(ct);
        var paths = inPaths
            .GroupBy(p => p.SlotId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<NamedOption>)[.. g.OrderBy(p => p.NamePl).Select(p => new NamedOption(p.Id, p.NamePl, p.NameEn))]);
        return new ProgramActivity(
            offer.Id,
            offer.Title,
            offer.Description,
            new NamedOption(edition.Id, edition.NamePl, edition.NameEn),
            new NamedOption(mainEvent.Id, mainEvent.NamePl, mainEvent.NameEn),
            await NamedAsync(db.ActivityTypes, offer.ActivityTypeId, ct),
            await NamedAsync(db.Units, offer.UnitId, ct),
            await NamedAsync(db.ScienceFields, offer.ScienceFieldId, ct),
            await NamedAsync(db.TargetGroups, offer.TargetGroupId, ct),
            [.. offer.Leaders.OrderBy(l => l.Id).Select(l => $"{l.FirstName} {l.LastName}")],
            offer.ImageId,
            edition.MainEvents.Count == 1,
            edition.WindowState(TimeWindowKind.Registration, today),
            window?.OpensOn,
            window?.ClosesOn,
            terms,
            waiting,
            paths);
    }

    public async Task<ProgramPathPage?> PathAsync(int pathId, DateOnly today, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var path = await PublicPaths(db).Include(p => p.Points).AsSplitQuery().FirstOrDefaultAsync(p => p.Id == pathId, ct);
        if (path is null)
        {
            return null;
        }

        var edition = await db.Editions.AsNoTracking()
            .Include(e => e.MainEvents)
            .Include(e => e.TimeWindows)
            .AsSplitQuery()
            .FirstAsync(e => e.MainEvents.Any(m => m.Id == path.MainEventId), ct);
        if (!edition.IsPublicOn(today))
        {
            return null;
        }

        var mainEvent = edition.MainEvents.First(m => m.Id == path.MainEventId);
        var window = edition.Window(TimeWindowKind.Registration);
        var terms = await PathTermsAsync(db, [.. path.Slots.Select(s => s.SlotId)], ct);
        var plan = terms.Values
            .Select(t => new ProgramPlanItem(PlanItemKind.Activity, t.Term.StartTime, t.Term.EndTime, t.Title, null, t.OfferId, t.Place, t.Term.IsCancelled))
            .Concat(path.Points.Select(p => new ProgramPlanItem(PlanItemKind.Point, p.StartTime, p.EndTime, p.NamePl, p.NameEn, null, p.Place, false)))
            .OrderBy(i => i.StartTime)
            .ThenBy(i => i.Kind)
            .ThenBy(i => i.EndTime);

        return new ProgramPathPage(
            ToProgramPath(path, TermsOf(path, terms)),
            new NamedOption(edition.Id, edition.NamePl, edition.NameEn),
            new NamedOption(mainEvent.Id, mainEvent.NamePl, mainEvent.NameEn),
            edition.MainEvents.Count == 1,
            edition.WindowState(TimeWindowKind.Registration, today),
            window?.OpensOn,
            window?.ClosesOn,
            [.. plan]);
    }

    public async Task<IReadOnlyList<PublicEdition>> CurrentEditionsAsync(DateOnly today, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var editions = await db.Editions.AsNoTracking()
            .Include(e => e.MainEvents)
            .Include(e => e.TimeWindows)
            .AsSplitQuery()
            .Where(e => e.IsPublished)
            .OrderBy(e => e.StartDate).ThenBy(e => e.Id)
            .ToListAsync(ct);

        return [.. editions.Where(e => e.IsPublicOn(today)).Select(e =>
    {
        var registration = e.Window(TimeWindowKind.Registration);
        return new PublicEdition(
            e.Id,
            e.NamePl,
            e.NameEn,
            e.DescriptionPl,
            e.DescriptionEn,
            e.StartDate,
            e.EndDate,
            e.WindowState(TimeWindowKind.Registration, today),
            registration?.OpensOn,
            registration?.ClosesOn,
            e.AcceptsOffers(today) ? e.Window(TimeWindowKind.OfferSubmission)?.ClosesOn : null,
            [.. e.MainEvents.OrderBy(m => m.StartDate).ThenBy(m => m.NamePl)
                .Select(m => new PublicMainEvent(m.Id, m.NamePl, m.NameEn))],
            e.ImageId);
    })];
    }

    private sealed record PathTermInfo(PathTerm Term, int OfferId, string Title, string Place);

    private static IQueryable<EducationPath> PublicPaths(AppDbContext db) =>
        db.Paths.AsNoTracking().Include(p => p.Slots).Where(p => p.IsPublished && p.Status == PathStatus.Active);

    private static async Task<IReadOnlyList<ProgramPath>> PathsAsync(AppDbContext db, IReadOnlyCollection<int> eventIds, CancellationToken ct)
    {
        var paths = await PublicPaths(db).Where(p => eventIds.Contains(p.MainEventId)).ToListAsync(ct);
        var terms = await PathTermsAsync(db, [.. paths.SelectMany(p => p.Slots.Select(s => s.SlotId)).Distinct()], ct);
        return [.. paths
            .Select(p => ToProgramPath(p, TermsOf(p, terms)))
            .OrderBy(p => p.Date)
            .ThenBy(p => p.StartTime)
            .ThenBy(p => p.NamePl)];
    }

    private static async Task<Dictionary<int, PathTermInfo>> PathTermsAsync(AppDbContext db, IReadOnlyCollection<int> slotIds, CancellationToken ct)
    {
        var rows = await (
            from slot in db.Slots.AsNoTracking()
            join offer in InProgram(db) on slot.OfferId equals offer.Id
            join location in db.Locations on slot.LocationId equals location.Id
            join b in db.Buildings on location.BuildingId equals b.Id into buildings
            from building in buildings.DefaultIfEmpty()
            where slotIds.Contains(slot.Id)
            select new
            {
                slot.Id,
                offer.MainEventId,
                slot.Date,
                slot.StartTime,
                slot.EndTime,
                slot.Capacity,
                slot.ReservedPlaces,
                IsCancelled = slot.Status == SlotStatus.Cancelled,
                OfferId = offer.Id,
                offer.Title,
                Place = building != null ? building.Name + ", " + location.Name : location.Name,
            })
            .ToListAsync(ct);

        return rows.ToDictionary(r => r.Id, r => new PathTermInfo(
            new PathTerm(r.Id, r.MainEventId, r.Date, r.StartTime, r.EndTime, r.Capacity, r.ReservedPlaces, r.IsCancelled),
            r.OfferId, r.Title, r.Place));
    }

    private static List<PathTerm> TermsOf(EducationPath path, Dictionary<int, PathTermInfo> terms) =>
        [.. path.Slots.Select(s => terms.GetValueOrDefault(s.SlotId)?.Term).OfType<PathTerm>()];

    private static ProgramPath ToProgramPath(EducationPath path, IReadOnlyList<PathTerm> terms)
    {
        var active = terms.Where(t => !t.IsCancelled).ToList();
        return new ProgramPath(
            path.Id,
            path.MainEventId,
            path.NamePl,
            path.NameEn,
            path.DescriptionPl,
            path.DescriptionEn,
            path.Date,
            path.MeetingPoint,
            path.MeetingTime,
            path.Mode,
            path.AllowedKinds,
            PathAvailability.FreePlaces(path, terms),
            active.Count > 0 ? active.Min(t => t.StartTime) : null,
            active.Count > 0 ? active.Max(t => t.EndTime) : null,
            active.Count,
            path.ImageId,
            [.. path.Slots.Select(s => s.SlotId)]);
    }

    private static IQueryable<Offer> InProgram(AppDbContext db) =>
        db.Offers.AsNoTracking().Where(o => o.Status == OfferStatus.Scheduled || o.Status == OfferStatus.Completed);

    private static async Task<IReadOnlyList<ProgramTerm>> TermsAsync(AppDbContext db, IQueryable<Offer> offers, CancellationToken ct) =>
        await (
            from offer in offers
            join slot in db.Slots on offer.Id equals slot.OfferId
            join location in db.Locations on slot.LocationId equals location.Id
            join b in db.Buildings on location.BuildingId equals b.Id into buildings
            from building in buildings.DefaultIfEmpty()
            join t in db.ActivityTypes on offer.ActivityTypeId equals t.Id into types
            from type in types.DefaultIfEmpty()
            join u in db.Units on offer.UnitId equals u.Id into units
            from unit in units.DefaultIfEmpty()
            join g in db.TargetGroups on offer.TargetGroupId equals g.Id into groups
            from targetGroup in groups.DefaultIfEmpty()
            orderby slot.Date, slot.StartTime, offer.Title, slot.Id
            select new ProgramTerm(
                slot.Id,
                offer.Id,
                offer.MainEventId,
                offer.Title,
                slot.Date,
                slot.StartTime,
                slot.EndTime,
                location.Name,
                building != null ? building.Name : null,
                slot.Capacity,
                slot.ReservedPlaces,
                slot.AllowedKinds,
                slot.Status == SlotStatus.Cancelled,
                db.Set<PathSlot>().Any(l => l.SlotId == slot.Id
                    && db.Paths.Any(p => p.Id == l.PathId && p.IsPublished && p.Status == PathStatus.Active)),
                offer.ActivityTypeId,
                type != null ? type.NamePl : null,
                type != null ? type.NameEn : null,
                offer.UnitId,
                unit != null ? unit.NamePl : null,
                unit != null ? unit.NameEn : null,
                offer.TargetGroupId,
                targetGroup != null ? targetGroup.NamePl : null,
                targetGroup != null ? targetGroup.NameEn : null,
                offer.ScienceFieldId,
                offer.ImageId,
                slot.Status == SlotStatus.Cancelled ? slot.CancellationMessage : null))
            .ToListAsync(ct);

    private static async Task<IReadOnlyList<NamedOption>> OptionsAsync<T>(IQueryable<T> entries, CancellationToken ct)
        where T : DictionaryEntry =>
        await entries.AsNoTracking()
            .OrderBy(e => e.SortOrder).ThenBy(e => e.NamePl)
            .Select(e => new NamedOption(e.Id, e.NamePl, e.NameEn))
            .ToListAsync(ct);

    private static async Task<NamedOption?> NamedAsync<T>(IQueryable<T> entries, int? id, CancellationToken ct)
        where T : DictionaryEntry =>
        id is null
            ? null
            : await entries.AsNoTracking()
                .Where(e => e.Id == id)
                .Select(e => new NamedOption(e.Id, e.NamePl, e.NameEn))
                .FirstOrDefaultAsync(ct);
}