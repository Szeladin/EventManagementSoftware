using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Reservations;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Paths;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.Infrastructure.Schedule;

namespace UbbEvents.Infrastructure.Reservations;

public sealed class ReservationRepository(AppDbContext db) : IReservationRepository
{
    public Task<Reservation?> FindAsync(int id, CancellationToken ct = default) =>
        db.Reservations.FirstOrDefaultAsync(r => r.Id == id, ct);

    public Task<SlotToReserve?> FindSlotAsync(int slotId, CancellationToken ct = default) => SlotAsync(slotId, inProgram: true, ct);

    public Task<SlotToReserve?> FindAnySlotAsync(int slotId, CancellationToken ct = default) => SlotAsync(slotId, inProgram: false, ct);

    private async Task<SlotToReserve?> SlotAsync(int slotId, bool inProgram, CancellationToken ct)
    {
        var found = await (
            from slot in db.Slots
            join offer in db.Offers on slot.OfferId equals offer.Id
            where slot.Id == slotId && (!inProgram || offer.Status == OfferStatus.Scheduled || offer.Status == OfferStatus.Completed)
            select new { Slot = slot, offer.MainEventId, offer.Title })
            .FirstOrDefaultAsync(ct);

        return found is null
            ? null
            : new SlotToReserve(found.Slot, found.MainEventId, found.Title, await new SlotRepository(db).PlaceNameAsync(found.Slot.LocationId, ct));
    }

    public Task<int> CountActiveAsync(string userId, int slotId, CancellationToken ct = default) =>
        db.Reservations.CountAsync(r => r.UserId == userId && r.SlotId == slotId && r.Status == ReservationStatus.Confirmed, ct);

    public Task<bool> HasActivePrivateOnSlotAsync(string userId, int slotId, CancellationToken ct = default) =>
        db.Reservations.AnyAsync(
            r => r.UserId == userId && r.SlotId == slotId && r.Kind == ReservationKind.Private && r.Status == ReservationStatus.Confirmed, ct);

    public Task<bool> HasActivePrivateOnPathAsync(string userId, int pathId, CancellationToken ct = default) =>
        db.Reservations.AnyAsync(
            r => r.UserId == userId && r.PathId == pathId && r.Kind == ReservationKind.Private && r.Status == ReservationStatus.Confirmed, ct);

    public void Add(Reservation reservation) => db.Reservations.Add(reservation);

    public async Task<bool> TryTakeSlotPlacesAsync(int slotId, int places, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(places);
        var updated = await db.Slots
            .Where(s => s.Id == slotId && s.Status != SlotStatus.Cancelled && s.Capacity != null && s.ReservedPlaces + places <= s.Capacity)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.ReservedPlaces, s => s.ReservedPlaces + places), ct);
        return updated == 1;
    }

    public async Task ReturnSlotPlacesAsync(int slotId, int places, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(places);
        var updated = await db.Slots
            .Where(s => s.Id == slotId && s.ReservedPlaces >= places)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.ReservedPlaces, s => s.ReservedPlaces - places), ct);
        if (updated != 1)
        {
            throw new InvalidOperationException($"Termin {slotId} nie ma {places} zajętych miejsc do zwolnienia.");
        }
    }

    public async Task<PathToReserve?> FindPathAsync(int pathId, CancellationToken ct = default)
    {
        var path = await db.Paths.AsNoTracking().Include(p => p.Slots).FirstOrDefaultAsync(p => p.Id == pathId, ct);
        return path is null ? null : new PathToReserve(path, await new PathRepository(db).TermsAsync([.. path.Slots.Select(s => s.SlotId)], ct));
    }

    public async Task<bool> TryTakePathPlacesAsync(
        int pathId, int places, bool firstBooking, IReadOnlyCollection<int> slotIds, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(places);
        var updated = await db.Paths
            .Where(p => p.Id == pathId && p.Status == PathStatus.Active && p.IsPublished
                && (p.Mode == PathMode.Exclusive ? !firstBooking || p.ReservedPlaces == 0 : p.ReservedPlaces + places <= p.Capacity))
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.ReservedPlaces, p => p.ReservedPlaces + places), ct);
        if (updated != 1)
        {
            return false;
        }

        foreach (var slotId in slotIds.Order())
        {
            if (!await TryTakeSlotPlacesAsync(slotId, places, ct))
            {
                return false;
            }
        }

        return true;
    }

    public async Task ReturnPathPlacesAsync(int pathId, int places, IReadOnlyCollection<int> slotIds, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(places);
        var updated = await db.Paths
            .Where(p => p.Id == pathId && p.ReservedPlaces >= places)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.ReservedPlaces, p => p.ReservedPlaces - places), ct);
        if (updated != 1)
        {
            throw new InvalidOperationException($"Ścieżka {pathId} nie ma {places} zajętych miejsc do zwolnienia.");
        }

        foreach (var slotId in slotIds.Order())
        {
            await ReturnSlotPlacesAsync(slotId, places, ct);
        }
    }

    public async Task<IReadOnlyList<Reservation>> ActiveOnPathAsync(int pathId, CancellationToken ct = default) =>
        await db.Reservations.Where(r => r.PathId == pathId && r.Status == ReservationStatus.Confirmed).ToListAsync(ct);

    public async Task<IReadOnlyList<ReminderCandidate>> ReminderCandidatesAsync(DateOnly today, CancellationToken ct = default)
    {
        var terms = await (
            from reservation in db.Reservations.AsNoTracking()
            join slot in db.Slots on reservation.SlotId equals (int?)slot.Id
            join offer in db.Offers on slot.OfferId equals offer.Id
            join mainEvent in db.Set<MainEvent>() on offer.MainEventId equals mainEvent.Id
            join edition in db.Editions on mainEvent.EditionId equals edition.Id
            where reservation.Status == ReservationStatus.Confirmed && reservation.ReminderSentAt == null && reservation.UserId != null
                && slot.Status != SlotStatus.Cancelled
                && slot.Date > today && slot.Date.AddDays(-edition.ReminderDaysBefore) <= today
            select new ReminderCandidate(reservation.Id, slot.Date, edition.ReminderDaysBefore, reservation.CreatedAt))
            .ToListAsync(ct);
        var paths = await (
            from reservation in db.Reservations.AsNoTracking()
            join path in db.Paths on reservation.PathId equals (int?)path.Id
            join mainEvent in db.Set<MainEvent>() on path.MainEventId equals mainEvent.Id
            join edition in db.Editions on mainEvent.EditionId equals edition.Id
            where reservation.Status == ReservationStatus.Confirmed && reservation.ReminderSentAt == null && reservation.UserId != null
                && path.Status == PathStatus.Active
                && path.Date > today && path.Date.AddDays(-edition.ReminderDaysBefore) <= today
            select new ReminderCandidate(reservation.Id, path.Date, edition.ReminderDaysBefore, reservation.CreatedAt))
            .ToListAsync(ct);
        return [.. terms.Concat(paths).OrderBy(c => c.Date).ThenBy(c => c.ReservationId)];
    }
}