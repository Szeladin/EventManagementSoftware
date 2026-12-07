using System.Globalization;
using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Audit;
using UbbEvents.Application.Privacy;
using UbbEvents.Domain.Audit;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Privacy;

public sealed class PrivacyRetention(IDbContextFactory<AppDbContext> factory) : IPrivacyRetention
{
    public async Task<int> DeleteAuditEntriesAsync(DateTimeOffset before, int batchSize, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var total = 0;
        int deleted;
        do
        {
            deleted = await db.AuditEntries.Where(e => e.At < before).OrderBy(e => e.Id).Take(batchSize).ExecuteDeleteAsync(ct);
            total += deleted;
        }
        while (deleted == batchSize);

        return total;
    }

    public async Task<IReadOnlyList<int>> EditionsEndedByAsync(DateOnly lastDay, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Editions.AsNoTracking()
            .Where(e => e.AnonymizedAt == null && e.EndDate <= lastDay)
            .OrderBy(e => e.EndDate)
            .ThenBy(e => e.Id)
            .Select(e => e.Id)
            .ToListAsync(ct);
    }

    public async Task<EditionAnonymization?> AnonymizeEditionAsync(int editionId, DateTimeOffset now, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var marked = await db.Editions
            .Where(e => e.Id == editionId && e.AnonymizedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.AnonymizedAt, now), ct);
        if (marked == 0)
        {
            return null;
        }

        var mainEvents = db.Set<MainEvent>().Where(m => m.EditionId == editionId).Select(m => m.Id);
        var offers = db.Offers.Where(o => mainEvents.Contains(o.MainEventId)).Select(o => o.Id);
        var slots = db.Slots.Where(s => offers.Contains(s.OfferId)).Select(s => s.Id);
        var paths = db.Paths.Where(p => mainEvents.Contains(p.MainEventId)).Select(p => p.Id);

        var anonymized = db.Reservations
            .Where(r => (r.SlotId != null && slots.Contains(r.SlotId.Value)) || (r.PathId != null && paths.Contains(r.PathId.Value)));

        var consents = await db.Consents
            .Where(c => c.ReservationId != null && anonymized.Select(r => r.Id).Contains(c.ReservationId.Value))
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.ReservationId, (int?)null), ct);
        var owners = (await anonymized.Where(r => r.UserId != null).Select(r => new { r.Id, r.UserId }).ToListAsync(ct))
            .ToDictionary(r => r.Id.ToString(CultureInfo.InvariantCulture), r => r.UserId);
        var keys = owners.Keys.ToList();
        var entries = (await db.AuditEntries
                .Where(e => e.EntityType == AuditEntities.Reservation && e.UserId != null && keys.Contains(e.EntityId!))
                .Select(e => new { e.Id, e.EntityId, e.UserId })
                .ToListAsync(ct))
            .Where(e => owners[e.EntityId!] == e.UserId)
            .Select(e => e.Id)
            .ToList();
        var logged = await db.AuditEntries
            .Where(e => entries.Contains(e.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.UserId, (string?)null), ct);

        var reservations = await anonymized
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.UserId, (string?)null)
                .SetProperty(r => r.GroupDescription, (string?)null)
                .SetProperty(r => r.CancellationNote, (string?)null), ct);
        var waitlist = await db.WaitlistEntries.Where(w => slots.Contains(w.SlotId)).ExecuteDeleteAsync(ct);
        var leaders = await db.Set<OfferLeader>()
            .Where(l => offers.Contains(l.OfferId))
            .AnonymizeAsync(ct);

        var proposals = 0;
        foreach (var request in await db.OfferChangeRequests.Where(c => offers.Contains(c.OfferId)).ToListAsync(ct))
        {
            if (request.AnonymizeLeaders(_ => true))
            {
                proposals++;
            }
        }

        db.AuditEntries.Add(AuditEntry.Create(
            now, null, AuditAction.Anonymize, AuditEntities.Edition, editionId.ToString(CultureInfo.InvariantCulture),
            AuditChanges.Details(
                ("Reservations", reservations), ("Leaders", leaders), ("Proposals", proposals), ("Waitlist", waitlist),
                ("Consents", consents), ("AuditEntries", logged))));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new EditionAnonymization(reservations, leaders, proposals, waitlist);
    }
}