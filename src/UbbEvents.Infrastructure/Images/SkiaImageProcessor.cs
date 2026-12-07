using SkiaSharp;
using UbbEvents.Application.Common;
using UbbEvents.Application.Images;
using UbbEvents.Domain.Images;

namespace UbbEvents.Infrastructure.Images;

public sealed class SkiaImageProcessor : IImageProcessor
{
    private static readonly SKSamplingOptions Sampling = new(SKCubicResampler.Mitchell);

    public Result<ProcessedImage> Process(byte[] content, ImageOwner owner)
    {
        if (content.LongLength > ImageRules.MaxBytes)
        {
            return Result.Fail<ProcessedImage>(AppErrors.ImageTooLarge);
        }

        using var data = SKData.CreateCopy(content);
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp))
        {
            return Result.Fail<ProcessedImage>(AppErrors.ImageInvalid);
        }

        var origin = codec.EncodedOrigin;
        var (width, height) = SwapsSides(origin) ? (codec.Info.Height, codec.Info.Width) : (codec.Info.Width, codec.Info.Height);
        var acceptable = Result.Try(() => ImageRules.EnsureAcceptable(width, height));
        if (!acceptable.Succeeded)
        {
            return Result.Fail<ProcessedImage>(acceptable.Error!);
        }

        using var upright = Decode(codec, owner, width, height, origin);
        if (upright is null)
        {
            return Result.Fail<ProcessedImage>(AppErrors.ImageInvalid);
        }

        var crop = ImageRules.Crop(upright.Width, upright.Height);
        using var source = SKImage.FromBitmap(upright);
        var variants = new List<ImageVariant>();
        foreach (var size in ImageRules.Variants(owner, crop))
        {
            using var target = new SKBitmap(new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
            using (var canvas = new SKCanvas(target))
            {
                canvas.Clear(SKColors.White);
                canvas.DrawImage(
                    source, SKRect.Create(crop.X, crop.Y, crop.Width, crop.Height), SKRect.Create(size.Width, size.Height), Sampling);
            }

            using var encoded = target.Encode(SKEncodedImageFormat.Webp, ImageRules.Quality);
            if (encoded is null)
            {
                return Result.Fail<ProcessedImage>(AppErrors.ImageInvalid);
            }

            variants.Add(new ImageVariant(size.Size, size.Width, size.Height, encoded.ToArray()));
        }

        var original = ImageRules.Crop(width, height);
        return Result.Ok(new ProcessedImage(original.Width, original.Height, variants));
    }

    private static SKBitmap? Decode(SKCodec codec, ImageOwner owner, int width, int height, SKEncodedOrigin origin)
    {
        var needed = ImageRules.SizesFor(owner).HasFlag(ImageSizes.Large) ? ImageRules.LargeWidth : ImageRules.MediumWidth;
        var cropWidth = ImageRules.Crop(width, height).Width;
        var info = codec.Info;
        if (cropWidth > needed)
        {
            var scaled = codec.GetScaledDimensions((float)needed / cropWidth);
            var candidate = info.WithSize(scaled.Width, scaled.Height);
            if (UprightCropWidth(candidate, origin) >= needed)
            {
                info = candidate;
            }
        }

        info = info.WithColorType(SKColorType.Rgba8888).WithAlphaType(SKAlphaType.Premul);
        var decoded = new SKBitmap(info);
        var result = codec.GetPixels(info, decoded.GetPixels());
        if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
        {
            decoded.Dispose();
            return null;
        }

        decoded.SetImmutable();
        var scale = Math.Min(1.0, (double)needed / UprightCropWidth(info, origin));
        if (origin == SKEncodedOrigin.TopLeft && scale == 1.0)
        {
            return decoded;
        }

        using (decoded)
        {
            return Orient(decoded, origin, scale);
        }
    }

    private static int UprightCropWidth(SKImageInfo info, SKEncodedOrigin origin) => SwapsSides(origin)
        ? ImageRules.Crop(info.Height, info.Width).Width
        : ImageRules.Crop(info.Width, info.Height).Width;

    private static bool SwapsSides(SKEncodedOrigin origin) =>
        origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;

    private static SKBitmap Orient(SKBitmap source, SKEncodedOrigin origin, double scale)
    {
        var swapped = SwapsSides(origin);
        var width = swapped ? source.Height : source.Width;
        var height = swapped ? source.Width : source.Height;
        var size = new SKSizeI((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale));
        var result = new SKBitmap(new SKImageInfo(size.Width, size.Height, source.ColorType, source.AlphaType));
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.Transparent);
        canvas.Scale((float)size.Width / width, (float)size.Height / height);
        var matrix = origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, width, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, width, 0, -1, height, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, height, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, width, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, width, -1, 0, height, 0, 0, 1),
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, height, 0, 0, 1),
            _ => SKMatrix.Identity,
        };
        canvas.Concat(in matrix);
        using var image = SKImage.FromBitmap(source);
        canvas.DrawImage(image, 0, 0, scale < 1.0 ? Sampling : SKSamplingOptions.Default);
        return result;
    }
}