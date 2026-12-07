using SkiaSharp;
using UbbEvents.Application.Common;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Images;
using UbbEvents.Infrastructure.Images;

namespace UbbEvents.IntegrationTests.Images;

public sealed class ImageProcessorTests
{
    private static readonly SkiaImageProcessor Processor = new();

    private static byte[] Picture(int width, int height, SKEncodedImageFormat format = SKEncodedImageFormat.Jpeg)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.SteelBlue);
        using var data = bitmap.Encode(format, 90);
        return data.ToArray();
    }

    private static bool IsWebp(byte[] content) =>
        content.Length > 12 && content.AsSpan(0, 4).SequenceEqual("RIFF"u8) && content.AsSpan(8, 4).SequenceEqual("WEBP"u8);

    [Fact]
    public void PhotoIsCroppedTo16By9AndSavedAsWebpVariants()
    {
        var result = Processor.Process(Picture(1600, 1200), ImageOwner.Offer);

        var image = result.Value!;
        Assert.Equal((1600, 900), (image.Width, image.Height));
        Assert.Equal([(400, 225), (1200, 675)], image.Variants.Select(v => (v.Width, v.Height)));
        Assert.All(image.Variants, v => Assert.True(IsWebp(v.Content)));
        Assert.Equal(ImageSizes.Small | ImageSizes.Medium, image.Sizes);
    }

    [Fact]
    public void EditionCoverGetsLargeVariantButSmallerPhotoIsNotEnlarged()
    {
        var image = Processor.Process(Picture(1000, 600, SKEncodedImageFormat.Png), ImageOwner.Edition).Value!;

        Assert.Equal([(400, 225), (1000, 562), (1000, 562)], image.Variants.Select(v => (v.Width, v.Height)));
        Assert.Equal(ImageSizes.Small | ImageSizes.Medium | ImageSizes.Large, image.Sizes);
    }

    [Theory]
    [InlineData(SKEncodedOrigin.TopLeft, "RGBY")]
    [InlineData(SKEncodedOrigin.TopRight, "GRYB")]
    [InlineData(SKEncodedOrigin.BottomRight, "YBGR")]
    [InlineData(SKEncodedOrigin.BottomLeft, "BYRG")]
    [InlineData(SKEncodedOrigin.LeftTop, "RBGY")]
    [InlineData(SKEncodedOrigin.RightTop, "BRYG")]
    [InlineData(SKEncodedOrigin.RightBottom, "YGBR")]
    [InlineData(SKEncodedOrigin.LeftBottom, "GYRB")]
    public void LargePhotoIsScaledAndTurnedByItsOrientation(SKEncodedOrigin origin, string corners)
    {
        var image = Processor.Process(WithOrientation(Quarters(3200, 3200), origin), ImageOwner.Edition).Value!;

        Assert.Equal((3200, 1800), (image.Width, image.Height));
        Assert.Equal([(400, 225), (1200, 675), (1920, 1080)], image.Variants.Select(v => (v.Width, v.Height)));
        Assert.All(image.Variants, v => Assert.Equal(corners, Corners(v.Content)));
    }

    [Fact]
    public void LargePngKeepsItsCorners()
    {
        var image = Processor.Process(Quarters(3200, 2000, SKEncodedImageFormat.Png), ImageOwner.Offer).Value!;

        Assert.Equal((3200, 1800), (image.Width, image.Height));
        Assert.Equal([(400, 225), (1200, 675)], image.Variants.Select(v => (v.Width, v.Height)));
        Assert.All(image.Variants, v => Assert.Equal("RGBY", Corners(v.Content)));
    }

    private static byte[] Quarters(int width, int height, SKEncodedImageFormat format = SKEncodedImageFormat.Jpeg)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            foreach (var (color, x, y) in new[] { (SKColors.Red, 0, 0), (SKColors.Lime, 1, 0), (SKColors.Blue, 0, 1), (SKColors.Yellow, 1, 1) })
            {
                using var paint = new SKPaint { Color = color };
                canvas.DrawRect(SKRect.Create(x * width / 2, y * height / 2, width / 2, height / 2), paint);
            }
        }

        using var data = bitmap.Encode(format, 100);
        return data.ToArray();
    }

    private static byte[] WithOrientation(byte[] jpeg, SKEncodedOrigin origin) =>
    [
        .. jpeg[..2],
        0xFF, 0xE1, 0, 34, .. "Exif"u8, 0, 0,
        (byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, (byte)origin, 0, 0, 0, 0, 0, 0,
        .. jpeg[2..],
    ];

    private static string Corners(byte[] content)
    {
        using var bitmap = SKBitmap.Decode(content);
        char At(int x, int y)
        {
            var color = bitmap.GetPixel(x, y);
            return (color.Red > 128, color.Green > 128, color.Blue > 128) switch
            {
                (true, false, false) => 'R',
                (false, true, false) => 'G',
                (false, false, true) => 'B',
                (true, true, false) => 'Y',
                _ => '?',
            };
        }

        var (right, bottom) = (bitmap.Width - 10, bitmap.Height - 10);
        return new string([At(10, 10), At(right, 10), At(10, bottom), At(right, bottom)]);
    }

    [Fact]
    public void TooSmallPhotoIsRejected() =>
        Assert.Equal(DomainErrors.ImageTooSmall, Processor.Process(Picture(640, 480), ImageOwner.Offer).Error);

    [Fact]
    public void FileThatIsNotPhotoIsRejected()
    {
        var gif = "GIF89a\u0001\0\u0001\0\0\0\0;"u8.ToArray();

        Assert.Equal(AppErrors.ImageInvalid, Processor.Process([1, 2, 3, 4, 5], ImageOwner.Offer).Error);
        Assert.Equal(AppErrors.ImageInvalid, Processor.Process(gif, ImageOwner.Offer).Error);
    }
}