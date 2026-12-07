using UbbEvents.Domain.Common;
using UbbEvents.Domain.Images;

namespace UbbEvents.Domain.Tests.Images;

public class ImageRulesTests
{
    [Theory]
    [InlineData(1920, 1080, 0, 0, 1920, 1080)]
    [InlineData(4000, 3000, 0, 375, 4000, 2250)]
    [InlineData(3000, 4000, 0, 1156, 3000, 1687)]
    [InlineData(4000, 1000, 1111, 0, 1777, 1000)]
    public void CropIsLargestCentredSixteenByNine(int width, int height, int x, int y, int cropWidth, int cropHeight) =>
        Assert.Equal(new ImageCrop(x, y, cropWidth, cropHeight), ImageRules.Crop(width, height));

    [Theory]
    [InlineData(799, 2000, DomainErrors.ImageTooSmall)]
    [InlineData(2000, 449, DomainErrors.ImageTooSmall)]
    [InlineData(8000, 5001, DomainErrors.ImageTooManyPixels)]
    [InlineData(100000, 100000, DomainErrors.ImageTooManyPixels)]
    public void SizeLimitsAreCheckedBeforeDecoding(int width, int height, string code) =>
        Assert.Equal(code, Assert.Throws<DomainException>(() => ImageRules.EnsureAcceptable(width, height)).Code);

    [Theory]
    [InlineData(800, 450)]
    [InlineData(8000, 5000)]
    public void BoundaryImagesAreAccepted(int width, int height) => ImageRules.EnsureAcceptable(width, height);

    [Fact]
    public void CoverAndBannerGetLargeVariantOthersDoNot()
    {
        var crop = new ImageCrop(0, 0, 4000, 2250);

        Assert.Equal([400, 1200, 1920], ImageRules.Variants(ImageOwner.Edition, crop).Select(v => v.Width));
        Assert.Equal([400, 1200, 1920], ImageRules.Variants(ImageOwner.Path, crop).Select(v => v.Width));
        Assert.Equal([400, 1200], ImageRules.Variants(ImageOwner.Offer, crop).Select(v => v.Width));
        Assert.Equal([400, 1200], ImageRules.Variants(ImageOwner.MainEvent, crop).Select(v => v.Width));
    }

    [Fact]
    public void SmallImageIsNotEnlarged()
    {
        var variants = ImageRules.Variants(ImageOwner.Edition, new ImageCrop(0, 0, 1000, 562));

        Assert.Equal(
            [new(ImageSizes.Small, 400, 225), new(ImageSizes.Medium, 1000, 562), new ImageVariantSize(ImageSizes.Large, 1000, 562)],
            variants);
    }

    [Theory]
    [InlineData(ImageSizes.Small | ImageSizes.Medium, ImageSizes.Large, ImageSizes.Medium)]
    [InlineData(ImageSizes.Small | ImageSizes.Medium | ImageSizes.Large, ImageSizes.Large, ImageSizes.Large)]
    [InlineData(ImageSizes.Small | ImageSizes.Medium, ImageSizes.Small, ImageSizes.Small)]
    [InlineData(ImageSizes.Medium, ImageSizes.Small, ImageSizes.Medium)]
    [InlineData(ImageSizes.None, ImageSizes.Medium, ImageSizes.None)]
    public void RequestedSizeFallsBackToNearestSmaller(ImageSizes available, ImageSizes requested, ImageSizes expected) =>
        Assert.Equal(expected, ImageRules.Pick(available, requested));
}
