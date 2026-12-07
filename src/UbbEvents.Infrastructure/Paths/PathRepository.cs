using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Paths;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Paths;

public sealed class PathRepository(AppDbContext db) : IPathRepository
{
    public Task<EducationPath?> FindAsync(int id, CancellationToken ct = default) =>
        db.Paths.Include(p => p.Slots).Include(p => p.Points).AsSplitQuery().FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task<IReadOnlyList<PathTerm>> TermsAsync(IReadOnlyCollection<int> slotIds, CancellationToken ct = default) =>
        await (
            from slot in db.Slots.AsNoTracking()
            join offer in db.Offers on slot.OfferId equals offer.Id
            where slotIds.Contains(slot.Id) && (offer.Status == OfferStatus.Scheduled || offer.Status == OfferStatus.Completed)
            select new PathTerm(
                slot.Id, offer.MainEventId, slot.Date, slot.StartTime, slot.EndTime, slot.Capacity, slot.ReservedPlaces,
                slot.Status == SlotStatus.Cancelled))
            .ToListAsync(ct);

    public Task<bool> HadReservationsAsync(int pathId, CancellationToken ct = default) =>
        db.Reservations.AnyAsync(r => r.PathId == pathId, ct);

    public async Task<ReservationKinds> ReservedKindsAsync(int pathId, CancellationToken ct = default) =>
        (await db.Reservations
            .Where(r => r.PathId == pathId && r.Status == ReservationStatus.Confirmed)
            .Select(r => r.Kind)
            .Distinct()
            .ToListAsync(ct))
        .Aggregate(ReservationKinds.None, (kinds, kind) => kinds | kind.AsFlag());

    public void Touch(EducationPath path) => db.Entry(path).Property(p => p.NamePl).IsModified = true;

    public void Add(EducationPath path) => db.Paths.Add(path);

    public void Remove(EducationPath path) => db.Paths.Remove(path);
}