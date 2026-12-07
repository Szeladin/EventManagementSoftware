using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Images;

public readonly record struct ImageCrop(int X, int Y, int Width, int Height);

public readonly record struct ImageVariantSize(ImageSizes Size, int Width, int Height);

public static class ImageRules
{
    public const long MaxBytes = 10 * 1024 * 1024;
    public const int MinWidth = 800;
    public const int MinHeight = 450;
    public const long MaxPixels = 40_000_000;
    public const int SmallWidth = 400;
    public const int MediumWidth = 1200;
    public const int LargeWidth = 1920;
    public const int Quality = 80;

    public static readonly TimeSpan UnusedLifetime = TimeSpan.FromHours(24);

    public static void EnsureAcceptable(int width, int height)
    {
        if ((long)width * height > MaxPixels)
        {
            throw new DomainException(DomainErrors.ImageTooManyPixels);
        }

        if (width < MinWidth || height < MinHeight)
        {
            throw new DomainException(DomainErrors.ImageTooSmall);
        }
    }

    public static ImageCrop Crop(int width, int height)
    {
        if ((long)width * 9 > (long)height * 16)
        {
            var croppedWidth = (int)((long)height * 16 / 9);
            return new ImageCrop((width - croppedWidth) / 2, 0, croppedWidth, height);
        }

        var croppedHeight = (int)((long)width * 9 / 16);
        return new ImageCrop(0, (height - croppedHeight) / 2, width, croppedHeight);
    }

    public static ImageSizes SizesFor(ImageOwner owner) => owner is ImageOwner.Edition or ImageOwner.Path
        ? ImageSizes.Small | ImageSizes.Medium | ImageSizes.Large
        : ImageSizes.Small | ImageSizes.Medium;

    public static IReadOnlyList<ImageVariantSize> Variants(ImageOwner owner, ImageCrop crop)
    {
        var sizes = SizesFor(owner);
        return [.. new[] { (ImageSizes.Small, SmallWidth), (ImageSizes.Medium, MediumWidth), (ImageSizes.Large, LargeWidth) }
            .Where(v => sizes.HasFlag(v.Item1))
            .Select(v =>
            {
                var width = Math.Min(v.Item2, crop.Width);
                var height = width == crop.Width ? crop.Height : (int)Math.Round(width * 9 / 16.0, MidpointRounding.AwayFromZero);
                return new ImageVariantSize(v.Item1, width, height);
            })];
    }

    public static int WidthOf(ImageSizes size) => size switch
    {
        ImageSizes.Small => SmallWidth,
        ImageSizes.Medium => MediumWidth,
        ImageSizes.Large => LargeWidth,
        _ => throw new ArgumentOutOfRangeException(nameof(size)),
    };

    public static ImageSizes Pick(ImageSizes available, ImageSizes requested)
    {
        foreach (var size in new[] { ImageSizes.Large, ImageSizes.Medium, ImageSizes.Small })
        {
            if (size <= requested && available.HasFlag(size))
            {
                return size;
            }
        }

        return available.HasFlag(ImageSizes.Small) ? ImageSizes.Small
            : available.HasFlag(ImageSizes.Medium) ? ImageSizes.Medium
            : available.HasFlag(ImageSizes.Large) ? ImageSizes.Large
            : ImageSizes.None;
    }
}