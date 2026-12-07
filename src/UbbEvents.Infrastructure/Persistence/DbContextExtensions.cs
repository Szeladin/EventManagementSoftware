using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Common;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Images;

namespace UbbEvents.Infrastructure.Persistence;

public static class DbContextExtensions
{
    public const string RowVersion = "RowVersion";

    public static async Task<Result> TrySaveAsync(this DbContext db, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return Result.Success;
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Fail(AppErrors.Concurrency);
        }
        catch (DbUpdateException ex) when (SqlErrors.IsImageLink(ex) && !RemovesImage(db))
        {
            return Result.Fail(DomainErrors.ImageUnavailable);
        }
        catch (DbUpdateException ex) when (SqlErrors.Classify(ex) is DbFailure.Duplicate or DbFailure.InUse)
        {
            return Result.Fail(SqlErrors.Classify(ex) == DbFailure.Duplicate ? AppErrors.DuplicateName : AppErrors.InUse);
        }
    }

    private static bool RemovesImage(DbContext db) =>
        db.ChangeTracker.Entries<StoredImage>().Any(e => e.State == EntityState.Deleted);

    public static bool TrySetRowVersion(this DbContext db, object entity, string? rowVersion)
    {
        var bytes = new byte[8];
        if (rowVersion is null || !Convert.TryFromBase64String(rowVersion, bytes, out var written) || written != bytes.Length)
        {
            return false;
        }

        db.Entry(entity).Property(RowVersion).OriginalValue = bytes;
        return true;
    }

    public static string RowVersionOf(this DbContext db, object entity) =>
        Convert.ToBase64String((byte[])db.Entry(entity).Property(RowVersion).CurrentValue!);
}