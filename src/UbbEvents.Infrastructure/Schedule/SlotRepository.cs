using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Schedule;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Offers;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Schedule;

public sealed class SlotRepository(AppDbContext db) : ISlotRepository
{
    public Task<Slot?> FindAsync(int offerId, int slotId, CancellationToken ct = default) =>
        db.Slots.FirstOrDefaultAsync(s => s.Id == slotId && s.OfferId == offerId, ct);

    public void Add(Slot slot) => db.Slots.Add(slot);

    public void Remove(Slot slot) => db.Slots.Remove(slot);

    public Task<int> CountActiveAsync(int offerId, CancellationToken ct = default) =>
        db.Slots.CountAsync(s => s.OfferId == offerId && s.Status == SlotStatus.Active, ct);

    public async Task<IReadOnlyList<PlannedSlot>> OverlappingAsync(
        DateOnly day, TimeOnly startTime, TimeOnly endTime, int exceptSlotId, CancellationToken ct = default)
    {
        var slots = await db.Slots.AsNoTracking()
            .Where(s => s.Date == day && s.StartTime < endTime && startTime < s.EndTime && s.Id != exceptSlotId
                && s.Status == SlotStatus.Active)
            .ToListAsync(ct);
        return await PlannedAsync(slots, ct);
    }

    public async Task<IReadOnlyList<Slot>> ForOfferAsync(int offerId, CancellationToken ct = default) =>
        await db.Slots
            .Where(s => s.OfferId == offerId)
            .OrderBy(s => s.Date).ThenBy(s => s.StartTime).ThenBy(s => s.Id)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<PlannedSlot>> OnDaysAsync(
        IReadOnlyCollection<DateOnly> days, int exceptOfferId, CancellationToken ct = default)
    {
        var dates = days.ToList();
        var slots = await db.Slots.AsNoTracking()
            .Where(s => dates.Contains(s.Date) && s.OfferId != exceptOfferId && s.Status == SlotStatus.Active)
            .ToListAsync(ct);
        return await PlannedAsync(slots, ct);
    }

    public Task<bool> InPublishedPathAsync(IReadOnlyCollection<int> slotIds, CancellationToken ct = default)
    {
        var ids = slotIds.ToList();
        return (
            from link in db.Set<PathSlot>()
            join path in db.Paths on link.PathId equals path.Id
            where ids.Contains(link.SlotId) && path.IsPublished && path.Status == PathStatus.Active
            select link.SlotId)
            .AnyAsync(ct);
    }

    public async Task RemoveAllAsync(IReadOnlyCollection<Slot> slots, CancellationToken ct = default)
    {
        var ids = slots.Select(s => s.Id).ToList();
        db.Set<PathSlot>().RemoveRange(await db.Set<PathSlot>().Where(l => ids.Contains(l.SlotId)).ToListAsync(ct));
        db.Slots.RemoveRange(slots);
    }

    public async Task<IReadOnlySet<int>> WithHistoryAsync(IReadOnlyCollection<int> slotIds, CancellationToken ct = default)
    {
        var ids = slotIds.ToList();
        var reserved = await db.Reservations
            .Where(r => r.SlotId != null && ids.Contains(r.SlotId.Value))
            .Select(r => r.SlotId!.Value)
            .Distinct()
            .ToListAsync(ct);
        var waiting = await db.WaitlistEntries.Where(w => ids.Contains(w.SlotId)).Select(w => w.SlotId).Distinct().ToListAsync(ct);
        return reserved.Union(waiting).ToHashSet();
    }

    private async Task<IReadOnlyList<PlannedSlot>> PlannedAsync(List<Slot> slots, CancellationToken ct)
    {
        var offerIds = slots.Select(s => s.OfferId).Distinct().ToList();
        var emails = (await db.Set<OfferLeader>().AsNoTracking()
            .Where(l => offerIds.Contains(l.OfferId))
            .Select(l => new { l.OfferId, l.Email })
            .ToListAsync(ct))
            .ToLookup(l => l.OfferId, l => l.Email);

        return [.. slots.Select(s => new PlannedSlot(
            s.Id, s.OfferId, s.LocationId, s.Date, s.StartTime, s.EndTime, [.. emails[s.OfferId]]))];
    }

    public async Task<IReadOnlyList<SlotConflictItem>> DescribeAsync(
        IReadOnlyList<SlotConflict> conflicts, CancellationToken ct = default)
    {
        var offerIds = conflicts.Select(c => c.Other.OfferId).Distinct().ToList();
        var locationIds = conflicts.Select(c => c.Other.LocationId).Distinct().ToList();
        var titles = await db.Offers.AsNoTracking()
            .Where(o => offerIds.Contains(o.Id))
            .ToDictionaryAsync(o => o.Id, o => o.Title, ct);
        var locations = await db.Locations.AsNoTracking()
            .Where(l => locationIds.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, l => l.Name, ct);
        var leaders = await db.Set<OfferLeader>().AsNoTracking()
            .Where(l => offerIds.Contains(l.OfferId))
            .Select(l => new { l.Email, l.FirstName, l.LastName })
            .ToListAsync(ct);

        return [.. conflicts.Select(c => new SlotConflictItem(
            c.Kind,
            titles[c.Other.OfferId],
            c.Other.StartTime,
            c.Other.EndTime,
            locations[c.Other.LocationId],
            c.LeaderEmail is null
                ? null
                : leaders
                    .Where(l => string.Equals(l.Email, c.LeaderEmail, StringComparison.OrdinalIgnoreCase))
                    .Select(l => $"{l.FirstName} {l.LastName}")
                    .FirstOrDefault()))];
    }

    public Task<SlotPlace?> PlaceAsync(int locationId, CancellationToken ct = default) => (
        from location in db.Locations.AsNoTracking()
        join b in db.Buildings on location.BuildingId equals b.Id into buildings
        from building in buildings.DefaultIfEmpty()
        where location.Id == locationId
        select new SlotPlace(
            location.Id, location.EditionId, location.IsActive, building != null && building.IsActive, location.Capacity))
        .FirstOrDefaultAsync(ct);

    public async Task<int> HeldPlacesAsync(int slotId, CancellationToken ct = default)
    {
        var direct = await db.Reservations
            .Where(r => r.SlotId == slotId && r.Status == ReservationStatus.Confirmed)
            .SumAsync(r => (int?)(r.ParticipantsCount + r.GuardiansCount), ct) ?? 0;
        var inPaths = await (
            from link in db.Set<PathSlot>()
            join path in db.Paths on link.PathId equals path.Id
            join reservation in db.Reservations on path.Id equals reservation.PathId
            where link.SlotId == slotId && path.Status == PathStatus.Active && reservation.Status == ReservationStatus.Confirmed
            select (int?)(reservation.ParticipantsCount + reservation.GuardiansCount))
            .SumAsync(ct) ?? 0;
        return direct + inPaths;
    }

    public async Task<ReservationKinds> ReservedKindsAsync(int slotId, CancellationToken ct = default) =>
        (await db.Reservations
            .Where(r => r.SlotId == slotId && r.Status == ReservationStatus.Confirmed)
            .Select(r => r.Kind)
            .Distinct()
            .ToListAsync(ct))
        .Aggregate(ReservationKinds.None, (kinds, kind) => kinds | kind.AsFlag());

    public Task<bool> IsInPathAsync(int slotId, CancellationToken ct = default) =>
        db.Set<PathSlot>().AnyAsync(l => l.SlotId == slotId, ct);

    public Task<bool> OfferInActivePathAsync(int offerId, CancellationToken ct = default) => (
        from link in db.Set<PathSlot>()
        join path in db.Paths on link.PathId equals path.Id
        join slot in db.Slots on link.SlotId equals slot.Id
        where slot.OfferId == offerId && path.Status == PathStatus.Active
        select link.SlotId)
        .AnyAsync(ct);

    public async Task<IReadOnlyList<Reservation>> AffectedAsync(int slotId, CancellationToken ct = default)
    {
        var pathIds = await ActivePathIds(slotId).ToListAsync(ct);
        return await db.Reservations
            .Where(r => r.Status == ReservationStatus.Confirmed
                && (r.SlotId == slotId || (r.PathId != null && pathIds.Contains(r.PathId.Value))))
            .OrderBy(r => r.Id)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<PathWithTerms>> ActivePathsAsync(int slotId, CancellationToken ct = default)
    {
        var pathIds = await ActivePathIds(slotId).ToListAsync(ct);
        var paths = await db.Paths.AsNoTracking().Where(p => pathIds.Contains(p.Id)).ToListAsync(ct);
        var terms = (await (
            from link in db.Set<PathSlot>().AsNoTracking()
            join slot in db.Slots on link.SlotId equals slot.Id
            join offer in db.Offers on slot.OfferId equals offer.Id
            where pathIds.Contains(link.PathId)
            select new
            {
                link.PathId,
                Term = new PathTerm(
                    slot.Id, offer.MainEventId, slot.Date, slot.StartTime, slot.EndTime, slot.Capacity, slot.ReservedPlaces,
                    slot.Status == SlotStatus.Cancelled),
            })
            .ToListAsync(ct))
            .ToLookup(t => t.PathId, t => t.Term);

        return [.. paths.Select(p => new PathWithTerms(p, [.. terms[p.Id]]))];
    }

    public Task<string> PlaceNameAsync(int locationId, CancellationToken ct = default) => (
        from location in db.Locations.AsNoTracking()
        join b in db.Buildings on location.BuildingId equals b.Id into buildings
        from building in buildings.DefaultIfEmpty()
        where location.Id == locationId
        select building != null ? building.Name + ", " + location.Name : location.Name)
        .FirstAsync(ct);

    private IQueryable<int> ActivePathIds(int slotId) =>
        from link in db.Set<PathSlot>().AsNoTracking()
        join path in db.Paths on link.PathId equals path.Id
        where link.SlotId == slotId && path.Status == PathStatus.Active
        select path.Id;

    public Task<IReadOnlyList<TermLine>> TermsAsync(int offerId, CancellationToken ct = default) => OfferReader.TermsAsync(db, offerId, ct);
}