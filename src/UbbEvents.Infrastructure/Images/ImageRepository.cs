using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Images;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Images;
using UbbEvents.Domain.Offers;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Images;

public sealed class ImageRepository(AppDbContext db) : IImageRepository
{
    public void Add(StoredImage image) => db.StoredImages.Add(image);

    public void Remove(StoredImage image) => db.StoredImages.Remove(image);

    public Task<StoredImage?> FindAsync(Guid id, CancellationToken ct = default) =>
        db.StoredImages.FirstOrDefaultAsync(i => i.Id == id, ct);
    public Task<int> CountUploadedSinceAsync(string userId, DateTimeOffset since, CancellationToken ct = default) =>
        db.StoredImages.CountAsync(i => i.UploadedById == userId && i.UploadedAt > since, ct);

    public async Task<IReadOnlyList<StoredImage>> UnusedAsync(DateTimeOffset uploadedBefore, int take, CancellationToken ct = default)
    {
        var inUse = ImageLinks.InUse(db);
        var pending = await db.OfferChangeRequests.AsNoTracking()
            .Where(r => r.Status == OfferChangeStatus.Pending)
            .ToListAsync(ct);
        var proposed = pending.Select(r => r.Proposed.ImageId).OfType<Guid>().Distinct().ToList();
        return await db.StoredImages
            .Where(i => i.UploadedAt <= uploadedBefore && !inUse.Any(used => used == i.Id) && !proposed.Contains(i.Id))
            .OrderBy(i => i.UploadedAt)
            .Take(take)
            .ToListAsync(ct);
    }
}

internal static class ImageLinks
{
    public static IQueryable<Guid?> InUse(AppDbContext db) =>
        db.Editions.Select(e => e.ImageId)
            .Concat(db.Set<MainEvent>().Select(m => m.ImageId))
            .Concat(db.Offers.Select(o => o.ImageId))
            .Concat(db.Paths.Select(p => p.ImageId));

    public static IQueryable<Guid?> Public(AppDbContext db)
    {
        var editions = db.Editions.Where(e => e.IsPublished);
        var mainEvents = db.Set<MainEvent>().Where(m => editions.Any(e => e.Id == m.EditionId));
        var offers = db.Offers.Where(o =>
            (o.Status == OfferStatus.Scheduled || o.Status == OfferStatus.Completed) && mainEvents.Any(m => m.Id == o.MainEventId));
        var paths = db.Paths.Where(p =>
            p.IsPublished && p.Status == Domain.Registrations.PathStatus.Active && mainEvents.Any(m => m.Id == p.MainEventId));
        return editions.Select(e => e.ImageId)
            .Concat(mainEvents.Select(m => m.ImageId))
            .Concat(offers.Select(o => o.ImageId))
            .Concat(paths.Select(p => p.ImageId));
    }
}