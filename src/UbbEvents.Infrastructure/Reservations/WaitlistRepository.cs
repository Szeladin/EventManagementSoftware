using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Reservations;
using UbbEvents.Domain.Registrations;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Reservations;

public sealed class WaitlistRepository(AppDbContext db) : IWaitlistRepository
{
    public Task<WaitlistEntry?> FindAsync(int id, CancellationToken ct = default) =>
        db.WaitlistEntries.FirstOrDefaultAsync(e => e.Id == id, ct);

    public Task<WaitlistEntry?> FindWaitingAsync(string userId, int slotId, CancellationToken ct = default) =>
        db.WaitlistEntries.FirstOrDefaultAsync(e => e.UserId == userId && e.SlotId == slotId && e.Status == WaitlistStatus.Waiting, ct);

    public async Task<IReadOnlyList<WaitlistEntry>> WaitingForSlotAsync(int slotId, CancellationToken ct = default) =>
        await db.WaitlistEntries
            .Where(e => e.SlotId == slotId && e.Status == WaitlistStatus.Waiting)
            .OrderBy(e => e.CreatedAt)
            .ThenBy(e => e.Id)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<int>> SlotsWithWaitingAsync(int limit, CancellationToken ct = default) =>
        await db.WaitlistEntries
            .Where(e => e.Status == WaitlistStatus.Waiting)
            .GroupBy(e => e.SlotId)
            .OrderBy(g => g.Min(e => e.CreatedAt))
            .Select(g => g.Key)
            .Take(limit)
            .ToListAsync(ct);

    public void Add(WaitlistEntry entry) => db.WaitlistEntries.Add(entry);
}