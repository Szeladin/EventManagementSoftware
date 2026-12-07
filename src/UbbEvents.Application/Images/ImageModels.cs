using UbbEvents.Domain.Images;

namespace UbbEvents.Application.Images;

public sealed record UploadedImage(Guid Id, int Width, int Height);

public sealed record ImageVariant(ImageSizes Size, int Width, int Height, byte[] Content);

public sealed record ProcessedImage(int Width, int Height, IReadOnlyList<ImageVariant> Variants)
{
    public ImageSizes Sizes => Variants.Aggregate(ImageSizes.None, (all, v) => all | v.Size);

    public long Bytes => Variants.Sum(v => (long)v.Content.Length);
}

public sealed record ImageUploadSettings(int UploadsPerHour);

public sealed record ImageAccess(bool IsPublic, string UploadedById, ImageSizes Sizes);

public sealed record ImageFile(Stream Content, bool IsPublic);