using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Schedule;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Schedule;

public sealed class ScheduleQueries(IDbContextFactory<AppDbContext> factory) : IScheduleQueries, IScheduleExportQueries
{
    public async Task<IReadOnlyList<ScheduleEventOption>> MainEventsAsync(MainEventAccess access, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var everywhere = access.Everywhere;
        var scoped = access.ScopedMainEvents.ToList();
        return await (
            from mainEvent in db.Set<MainEvent>().AsNoTracking()
            join edition in db.Editions on mainEvent.EditionId equals edition.Id
            where everywhere || scoped.Contains(mainEvent.Id)
            orderby edition.StartDate descending, mainEvent.StartDate, mainEvent.NamePl
            select new ScheduleEventOption(
                mainEvent.Id, mainEvent.NamePl, mainEvent.NameEn, edition.NamePl, edition.NameEn,
                mainEvent.StartDate, mainEvent.EndDate))
            .ToListAsync(ct);
    }

    public async Task<ScheduleOfferPage> ListAsync(
        MainEventAccess access, ScheduleListFilter filter, int skip, int take, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var everywhere = access.Everywhere;
        var scoped = access.ScopedMainEvents.ToList();
        var query =
            from offer in db.Offers.AsNoTracking()
            join mainEvent in db.Set<MainEvent>() on offer.MainEventId equals mainEvent.Id
            where (offer.Status == OfferStatus.Accepted || offer.Status == OfferStatus.Scheduled)
                && (everywhere || scoped.Contains(offer.MainEventId))
            select new { Offer = offer, MainEvent = mainEvent };

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();
            query = query.Where(r => r.Offer.Title.Contains(term));
        }

        if (filter.MainEventId is int mainEventId)
        {
            query = query.Where(r => r.Offer.MainEventId == mainEventId);
        }

        query = filter.State switch
        {
            SchedulePlanState.ToPlan => query.Where(r => r.Offer.Status == OfferStatus.Accepted),
            SchedulePlanState.Planned => query.Where(r => r.Offer.Status == OfferStatus.Scheduled),
            _ => query,
        };

        var total = await query.CountAsync(ct);
        var items = await (
            from row in query
            join u in db.Units on row.Offer.UnitId equals u.Id into units
            from unit in units.DefaultIfEmpty()
            join t in db.ActivityTypes on row.Offer.ActivityTypeId equals t.Id into types
            from type in types.DefaultIfEmpty()
            orderby row.MainEvent.StartDate, row.MainEvent.NamePl, row.Offer.Title, row.Offer.Id
            select new ScheduleOfferItem(
                row.Offer.Id,
                row.Offer.Title,
                row.Offer.Status,
                row.MainEvent.NamePl,
                row.MainEvent.NameEn,
                unit != null ? unit.NamePl : null,
                unit != null ? unit.NameEn : null,
                type != null ? type.NamePl : null,
                type != null ? type.NameEn : null,
                row.Offer.DurationMinutes,
                row.Offer.Repetitions ?? 1,
                db.Slots.Count(s => s.OfferId == row.Offer.Id && s.Status == SlotStatus.Active)))
            .Skip(skip)
            .Take(take)
            .ToListAsync(ct);

        return new ScheduleOfferPage(items, total);
    }

    public async Task<SchedulePlan?> GetAsync(int offerId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var offer = await db.Offers.AsNoTracking()
            .Include(o => o.Leaders)
            .FirstOrDefaultAsync(o => o.Id == offerId, ct);
        if (offer is null || !offer.IsPlannable)
        {
            return null;
        }

        var mainEvent = await db.Set<MainEvent>().AsNoTracking().SingleAsync(m => m.Id == offer.MainEventId, ct);
        var edition = await db.Editions.AsNoTracking().SingleAsync(e => e.Id == mainEvent.EditionId, ct);
        var slots = await SlotsAsync(db, offerId, ct);
        var locations = await LocationsAsync(db, edition.Id, [.. slots.Select(s => s.LocationId), offer.PreferredLocationId ?? 0], ct);

        return new SchedulePlan(
            offer.Id,
            offer.Title,
            offer.Status,
            new NamedOption(edition.Id, edition.NamePl, edition.NameEn),
            new ScheduleEventOption(
                mainEvent.Id, mainEvent.NamePl, mainEvent.NameEn, edition.NamePl, edition.NameEn,
                mainEvent.StartDate, mainEvent.EndDate),
            await NamedAsync(db.ActivityTypes, offer.ActivityTypeId, ct),
            await NamedAsync(db.Units, offer.UnitId, ct),
            offer.DurationMinutes,
            offer.Repetitions,
            offer.MaxParticipants,
            locations.FirstOrDefault(l => l.Id == offer.PreferredLocationId),
            [.. offer.Leaders.OrderBy(l => l.Id).Select(l => $"{l.FirstName} {l.LastName}")],
            offer.RequiredSlots,
            slots,
            locations);
    }

    public async Task<IReadOnlyList<GridRow>> GridAsync(DateOnly day, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await (
            from slot in db.Slots.AsNoTracking()
            join offer in db.Offers on slot.OfferId equals offer.Id
            join location in db.Locations on slot.LocationId equals location.Id
            join b in db.Buildings on location.BuildingId equals b.Id into buildings
            from building in buildings.DefaultIfEmpty()
            where slot.Date == day && slot.Status == SlotStatus.Active
            orderby slot.StartTime, slot.Id
            select new GridRow(
                slot.Id,
                slot.OfferId,
                offer.MainEventId,
                offer.Title,
                slot.StartTime,
                slot.EndTime,
                slot.Capacity,
                location.Id,
                location.Name,
                building != null ? building.Name : null,
                location.Capacity))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ScheduleExportRow>> ExportAsync(
        MainEventAccess access, int? mainEventId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var everywhere = access.Everywhere;
        var scoped = access.ScopedMainEvents.ToList();
        var query =
            from slot in db.Slots.AsNoTracking()
            join offer in db.Offers on slot.OfferId equals offer.Id
            join mainEvent in db.Set<MainEvent>() on offer.MainEventId equals mainEvent.Id
            join location in db.Locations on slot.LocationId equals location.Id
            join b in db.Buildings on location.BuildingId equals b.Id into buildings
            from building in buildings.DefaultIfEmpty()
            join u in db.Units on offer.UnitId equals u.Id into units
            from unit in units.DefaultIfEmpty()
            where everywhere || scoped.Contains(offer.MainEventId)
            select new { Slot = slot, Offer = offer, MainEvent = mainEvent, Location = location, Building = building, Unit = unit };

        if (mainEventId is int id)
        {
            query = query.Where(r => r.Offer.MainEventId == id);
        }

        var rows = await query
            .OrderBy(r => r.Slot.Date)
            .ThenBy(r => r.Building == null)
            .ThenBy(r => r.Building!.Name)
            .ThenBy(r => r.Location.Name)
            .ThenBy(r => r.Slot.StartTime)
            .ThenBy(r => r.Slot.Id)
            .Select(r => new
            {
                r.Slot,
                r.Offer.Title,
                MainEventNamePl = r.MainEvent.NamePl,
                MainEventNameEn = r.MainEvent.NameEn,
                BuildingName = r.Building != null ? r.Building.Name : null,
                LocationName = r.Location.Name,
                UnitNamePl = r.Unit != null ? r.Unit.NamePl : null,
                UnitNameEn = r.Unit != null ? r.Unit.NameEn : null,
            })
            .ToListAsync(ct);

        var slotIds = rows.Select(r => r.Slot.Id).ToList();
        var paths = (await (
            from link in db.Set<PathSlot>().AsNoTracking()
            join path in db.Paths on link.PathId equals path.Id
            where slotIds.Contains(link.SlotId) && path.Status == PathStatus.Active
            orderby path.NamePl, path.Id
            select new { link.SlotId, Path = new NamedOption(path.Id, path.NamePl, path.NameEn) })
            .ToListAsync(ct))
            .ToLookup(l => l.SlotId, l => l.Path);

        return [.. rows.Select(r => new ScheduleExportRow(
            r.Slot.Id, r.MainEventNamePl, r.MainEventNameEn, r.Slot.Date, r.Slot.StartTime, r.Slot.EndTime, r.BuildingName,
            r.LocationName, r.Slot.OfferId, r.Title, r.UnitNamePl, r.UnitNameEn, r.Slot.Capacity, r.Slot.ReservedPlaces,
            r.Slot.AllowedKinds, r.Slot.Status, [.. paths[r.Slot.Id]]))];
    }

    private static async Task<IReadOnlyList<SlotItem>> SlotsAsync(AppDbContext db, int offerId, CancellationToken ct)
    {
        var rows = await (
            from slot in db.Slots.AsNoTracking()
            join location in db.Locations on slot.LocationId equals location.Id
            join b in db.Buildings on location.BuildingId equals b.Id into buildings
            from building in buildings.DefaultIfEmpty()
            where slot.OfferId == offerId
            orderby slot.Date, slot.StartTime, slot.Id
            select new
            {
                Slot = slot,
                LocationName = location.Name,
                BuildingName = building != null ? building.Name : null,
                RoomCapacity = location.Capacity,
                Direct = db.Reservations.Count(r => r.SlotId == slot.Id && r.Status == ReservationStatus.Confirmed),
                HasHistory = db.Reservations.Any(r => r.SlotId == slot.Id) || db.WaitlistEntries.Any(w => w.SlotId == slot.Id),
            })
            .ToListAsync(ct);

        var inPaths = (await (
            from link in db.Set<PathSlot>().AsNoTracking()
            join path in db.Paths on link.PathId equals path.Id
            join slot in db.Slots on link.SlotId equals slot.Id
            where slot.OfferId == offerId
            orderby path.NamePl
            select new
            {
                link.SlotId,
                path.NamePl,
                Reservations = path.Status == PathStatus.Active
                    ? db.Reservations.Count(r => r.PathId == path.Id && r.Status == ReservationStatus.Confirmed)
                    : 0,
            })
            .ToListAsync(ct))
            .ToLookup(l => l.SlotId);

        return [.. rows.Select(r => new SlotItem(
            r.Slot.Id, r.Slot.Date, r.Slot.StartTime, r.Slot.EndTime, r.Slot.LocationId, r.LocationName, r.BuildingName,
            r.Slot.Capacity, r.RoomCapacity, r.Slot.ReservedPlaces, r.Slot.AllowedKinds, r.Slot.Status,
            r.Slot.CancellationMessage, r.Direct + inPaths[r.Slot.Id].Sum(l => l.Reservations),
            [.. inPaths[r.Slot.Id].Select(l => l.NamePl)], r.HasHistory))];
    }

    private static async Task<IReadOnlyList<PlanLocation>> LocationsAsync(
        AppDbContext db, int editionId, List<int> usedIds, CancellationToken ct)
    {
        var rooms = await (
            from location in db.Locations.AsNoTracking()
            join building in db.Buildings on location.BuildingId equals building.Id
            where (location.IsActive && building.IsActive) || usedIds.Contains(location.Id)
            orderby building.Name, location.Name
            select new PlanLocation(location.Id, location.Name, building.Name, null, location.Capacity))
            .ToListAsync(ct);

        var temporary = await db.Locations.AsNoTracking()
            .Where(l => l.EditionId == editionId && (l.IsActive || usedIds.Contains(l.Id)))
            .OrderBy(l => l.Name)
            .Select(l => new PlanLocation(l.Id, l.Name, null, l.EditionId, l.Capacity))
            .ToListAsync(ct);

        return [.. rooms, .. temporary];
    }

    private static async Task<NamedOption?> NamedAsync<T>(IQueryable<T> entries, int? id, CancellationToken ct)
        where T : DictionaryEntry =>
        id is null
            ? null
            : await entries.AsNoTracking()
                .Where(e => e.Id == id)
                .Select(e => new NamedOption(e.Id, e.NamePl, e.NameEn))
                .FirstOrDefaultAsync(ct);
}