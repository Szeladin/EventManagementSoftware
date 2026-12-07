using UbbEvents.Application.Common;
using UbbEvents.Domain.Images;

namespace UbbEvents.Application.Images;

public interface IImageProcessor
{
    Result<ProcessedImage> Process(byte[] content, ImageOwner owner);
}

public interface IImageFiles
{
    Task SaveAsync(Guid id, IReadOnlyList<ImageVariant> variants, CancellationToken ct = default);

    Stream? Open(Guid id, ImageSizes size);

    void Delete(Guid id);
}

public interface IImageRepository
{
    void Add(StoredImage image);

    void Remove(StoredImage image);

    Task<StoredImage?> FindAsync(Guid id, CancellationToken ct = default);

    Task<int> CountUploadedSinceAsync(string userId, DateTimeOffset since, CancellationToken ct = default);

    Task<IReadOnlyList<StoredImage>> UnusedAsync(DateTimeOffset uploadedBefore, int take, CancellationToken ct = default);
}

public interface IImageQueries
{
    Task<ImageAccess?> AccessAsync(Guid id, CancellationToken ct = default);
}