using UbbEvents.Application.Common;
using UbbEvents.Application.Images;
using UbbEvents.Domain.Images;

namespace UbbEvents.Application.Tests.Images;

public sealed class FakeImageRepository : IImageRepository
{
    public List<StoredImage> Stored { get; } = [];

    public List<StoredImage> Removed { get; } = [];

    public HashSet<Guid> Used { get; } = [];

    public void Add(StoredImage image) => Stored.Add(image);

    public void Remove(StoredImage image) => Removed.Add(image);

    public Task<StoredImage?> FindAsync(Guid id, CancellationToken ct = default) =>
        Task.FromResult(Stored.FirstOrDefault(i => i.Id == id));
    public Task<int> CountUploadedSinceAsync(string userId, DateTimeOffset since, CancellationToken ct = default) =>
        Task.FromResult(Stored.Count(i => i.UploadedById == userId && i.UploadedAt > since));

    public Task<IReadOnlyList<StoredImage>> UnusedAsync(DateTimeOffset uploadedBefore, int take, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<StoredImage>>([.. Stored.Where(i => i.UploadedAt <= uploadedBefore && !Used.Contains(i.Id)).Take(take)]);
}

public sealed class FakeImageProcessor : IImageProcessor
{
    public string? Error { get; set; }

    public Result<ProcessedImage> Process(byte[] content, ImageOwner owner) => Error is not null
        ? Result.Fail<ProcessedImage>(Error)
        : Result.Ok(new ProcessedImage(1600, 900, [new ImageVariant(ImageSizes.Small, 400, 225, [1, 2]), new ImageVariant(ImageSizes.Medium, 1200, 675, [3])]));
}

public sealed class FakeImageFiles : IImageFiles
{
    public Dictionary<Guid, IReadOnlyList<ImageVariant>> Saved { get; } = [];

    public List<Guid> Deleted { get; } = [];

    public Task SaveAsync(Guid id, IReadOnlyList<ImageVariant> variants, CancellationToken ct = default)
    {
        Saved[id] = variants;
        return Task.CompletedTask;
    }

    public Stream? Open(Guid id, ImageSizes size) =>
        Saved.TryGetValue(id, out var variants) && variants.FirstOrDefault(v => v.Size == size) is { } variant
            ? new MemoryStream(variant.Content)
            : null;

    public void Delete(Guid id) => Deleted.Add(id);
}

public sealed class FakeImageQueries : IImageQueries
{
    public Dictionary<Guid, ImageAccess> Access { get; } = [];

    public Task<ImageAccess?> AccessAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Access.GetValueOrDefault(id));
}