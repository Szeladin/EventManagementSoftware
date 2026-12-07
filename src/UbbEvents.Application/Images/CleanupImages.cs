using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Images;

namespace UbbEvents.Application.Images;

[InternalOnly]
public sealed class CleanupImages(IUnitOfWorkFactory units, IImageFiles files, TimeProvider time, AccessGuard guard)
{
    public const int BatchSize = 100;

    public async Task<int> ExecuteAsync(CancellationToken ct = default)
    {
        await guard.EnsureAsync<CleanupImages>(ct);

        await using var work = await units.BeginAsync(ct);
        var unused = await work.Images.UnusedAsync(time.GetUtcNow() - ImageRules.UnusedLifetime, BatchSize, ct);
        if (unused.Count == 0)
        {
            return 0;
        }

        foreach (var image in unused)
        {
            work.Images.Remove(image);
        }

        var saved = await work.SaveAsync(ct);
        if (!saved.Succeeded)
        {
            return 0;
        }

        foreach (var image in unused)
        {
            files.Delete(image.Id);
        }

        return unused.Count;
    }
}