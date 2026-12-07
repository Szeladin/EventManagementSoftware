using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Offers;
using UbbEvents.Domain.Offers;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Offers;

public sealed class OfferRepository(AppDbContext db) : IOfferRepository
{
    public Task<Offer?> FindMineAsync(int id, string authorId, CancellationToken ct = default) =>
        db.Offers.Include(o => o.Leaders).Include(o => o.Equipment).AsSplitQuery()
            .FirstOrDefaultAsync(o => o.Id == id && o.AuthorId == authorId, ct);

    public Task<Offer?> FindAsync(int id, CancellationToken ct = default) =>
        db.Offers.Include(o => o.Leaders).Include(o => o.Equipment).AsSplitQuery()
            .FirstOrDefaultAsync(o => o.Id == id, ct);

    public async Task<IReadOnlyList<Offer>> FinishedAsync(DateOnly day, TimeOnly timeOfDay, int take, CancellationToken ct = default) =>
    await db.Offers
        .Where(o => o.Status == OfferStatus.Scheduled
            && db.Slots.Any(s => s.OfferId == o.Id)
            && !db.Slots.Any(s => s.OfferId == o.Id && (s.Date > day || (s.Date == day && s.EndTime > timeOfDay))))
        .OrderBy(o => o.Id)
        .Take(take)
        .ToListAsync(ct);

    public bool TrySetVersion(Offer offer, string? rowVersion) => db.TrySetRowVersion(offer, rowVersion);

    public void Add(Offer offer) => db.Offers.Add(offer);

    public void Remove(Offer offer) => db.Offers.Remove(offer);

    public Task<OfferChangeRequest?> FindPendingChangeAsync(int offerId, CancellationToken ct = default) =>
        db.OfferChangeRequests.FirstOrDefaultAsync(r => r.OfferId == offerId && r.Status == OfferChangeStatus.Pending, ct);

    public void AddChange(OfferChangeRequest request) => db.OfferChangeRequests.Add(request);
}