using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Editions;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Editions;

public sealed class EditionRepository(AppDbContext db) : IEditionRepository
{
    public Task<Edition?> FindAsync(int id, CancellationToken ct = default) =>
        db.Editions.Include(e => e.MainEvents).Include(e => e.TimeWindows).FirstOrDefaultAsync(e => e.Id == id, ct);

    public Task<Edition?> FindByMainEventAsync(int mainEventId, CancellationToken ct = default) =>
        db.Editions.Include(e => e.MainEvents).Include(e => e.TimeWindows)
            .FirstOrDefaultAsync(e => e.MainEvents.Any(m => m.Id == mainEventId), ct);

    public Task<bool> ExistsAsync(int id, CancellationToken ct = default) => db.Editions.AnyAsync(e => e.Id == id, ct);

    public bool TrySetVersion(Edition edition, string? rowVersion) => db.TrySetRowVersion(edition, rowVersion);

    public void Add(Edition edition) => db.Add(edition);

    public async Task<EditionContents> ContentsAsync(int editionId, CancellationToken ct = default)
    {
        var mainEvents = db.Set<MainEvent>().Where(m => m.EditionId == editionId).Select(m => m.Id);
        var statuses = await db.Offers
            .Where(o => mainEvents.Contains(o.MainEventId))
            .GroupBy(o => o.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        int Count(params OfferStatus[] wanted) => statuses.Where(s => wanted.Contains(s.Status)).Sum(s => s.Count);

        var slots = db.Slots.Where(s => db.Offers.Any(o => o.Id == s.OfferId && mainEvents.Contains(o.MainEventId))).Select(s => s.Id);
        var paths = db.Paths.Where(p => mainEvents.Contains(p.MainEventId)).Select(p => p.Id);
        var reservations = await db.Reservations.CountAsync(
            r => (r.SlotId != null && slots.Contains(r.SlotId.Value)) || (r.PathId != null && paths.Contains(r.PathId.Value)), ct);
        var waiting = await db.WaitlistEntries.CountAsync(w => slots.Contains(w.SlotId), ct);

        var drafts = Count(OfferStatus.Draft);
        var closed = Count(OfferStatus.Cancelled, OfferStatus.Rejected);
        return new EditionContents(drafts, closed, statuses.Sum(s => s.Count) - drafts - closed, reservations + waiting);
    }

    public async Task RemoveAsync(Edition edition, CancellationToken ct = default)
    {
        var mainEvents = edition.MainEvents.Select(m => m.Id).ToList();
        var offers = await db.Offers.Where(o => mainEvents.Contains(o.MainEventId)).ToListAsync(ct);
        var offerIds = offers.Select(o => o.Id).ToList();
        db.RemoveRange(await db.Paths.Include(p => p.Slots).Where(p => mainEvents.Contains(p.MainEventId)).ToListAsync(ct));
        db.RemoveRange(await db.Slots.Where(s => offerIds.Contains(s.OfferId)).ToListAsync(ct));
        db.RemoveRange(offers);
        db.CoordinatorScopes.RemoveRange(await db.CoordinatorScopes.Where(s => s.EditionId == edition.Id).ToListAsync(ct));
        db.Remove(edition);
    }

    public async Task<bool> HasScheduleOutsideAsync(int mainEventId, DateOnly startDate, DateOnly endDate, CancellationToken ct = default) =>
        await db.Slots.AnyAsync(
            s => (s.Date < startDate || s.Date > endDate) && db.Offers.Any(o => o.Id == s.OfferId && o.MainEventId == mainEventId), ct)
        || await db.Paths.AnyAsync(p => p.MainEventId == mainEventId && (p.Date < startDate || p.Date > endDate), ct);

    public Task<int> UpcomingReservationsAsync(int editionId, DateOnly today, CancellationToken ct = default)
    {
        var mainEvents = db.Set<MainEvent>().Where(m => m.EditionId == editionId).Select(m => m.Id);
        return db.Reservations.CountAsync(
            r => r.Status == ReservationStatus.Confirmed
                && ((r.SlotId != null && db.Slots.Any(s => s.Id == r.SlotId && s.Date >= today
                        && db.Offers.Any(o => o.Id == s.OfferId && mainEvents.Contains(o.MainEventId))))
                    || (r.PathId != null && db.Paths.Any(p => p.Id == r.PathId && p.Date >= today && mainEvents.Contains(p.MainEventId)))),
            ct);
    }
}