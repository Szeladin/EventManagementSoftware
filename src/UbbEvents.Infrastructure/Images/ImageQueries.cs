using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Images;
using UbbEvents.Domain.Images;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Images;

public sealed class ImageQueries(IDbContextFactory<AppDbContext> factory) : IImageQueries
{
    public async Task<ImageAccess?> AccessAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var image = await db.StoredImages.AsNoTracking()
            .Where(i => i.Id == id && i.Status != ImageStatus.Removed)
            .Select(i => new { i.UploadedById, i.Sizes })
            .FirstOrDefaultAsync(ct);
        if (image is null)
        {
            return null;
        }

        var isPublic = await ImageLinks.Public(db).AnyAsync(imageId => imageId == id, ct);
        return new ImageAccess(isPublic, image.UploadedById, image.Sizes);
    }
}