using UbbEvents.Domain.Common;
using UbbEvents.Domain.Images;

namespace UbbEvents.Domain.Tests.Images;

public class StoredImageTests
{
    private const string User = "user-1";
    private static readonly DateTimeOffset Now = new(2027, 5, 1, 10, 0, 0, TimeSpan.Zero);

    private static StoredImage Image(ImageOwner owner = ImageOwner.Offer) =>
        StoredImage.Create(Guid.NewGuid(), owner, User, true, 1920, 1080, 120_000, ImageSizes.Small | ImageSizes.Medium, Now);

    [Fact]
    public void ImageWithoutRightsStatementIsRefused()
    {
        var ex = Assert.Throws<DomainException>(() =>
            StoredImage.Create(Guid.NewGuid(), ImageOwner.Offer, User, false, 1920, 1080, 1, ImageSizes.Small, Now));

        Assert.Equal(DomainErrors.ImageRightsRequired, ex.Code);
    }

    [Fact]
    public void NewImageWaitsForAssignment()
    {
        var image = Image();

        Assert.Equal(ImageStatus.Uploaded, image.Status);
        Assert.True(image.RightsConfirmed);
        Assert.Equal(Now, image.UploadedAt);

        image.MarkAttached();
        Assert.Equal(ImageStatus.Attached, image.Status);
    }

    [Fact]
    public void OnlyUploaderCanUseNewImage()
    {
        var image = Image();

        image.EnsureUsableBy(ImageOwner.Offer, User);
        Assert.Equal(
            DomainErrors.ImageUnavailable,
            Assert.Throws<DomainException>(() => image.EnsureUsableBy(ImageOwner.Offer, "user-2")).Code);
    }

    [Fact]
    public void ImageCannotMoveToAnotherKindOfObject() =>
        Assert.Equal(
            DomainErrors.ImageUnavailable,
            Assert.Throws<DomainException>(() => Image().EnsureUsableBy(ImageOwner.Edition, User)).Code);

    [Fact]
    public void RemovedImageNeedsReasonAndCannotBeUsedAgain()
    {
        var image = Image();
        image.MarkAttached();

        Assert.Equal(DomainErrors.NameRequired, Assert.Throws<DomainException>(() => image.Remove("coordinator", "  ", Now)).Code);

        image.Remove("coordinator", " Zdjęcie przedstawia osoby bez zgody. ", Now);

        Assert.Equal(ImageStatus.Removed, image.Status);
        Assert.Equal("Zdjęcie przedstawia osoby bez zgody.", image.RemovedReason);
        Assert.Equal("coordinator", image.RemovedById);
        Assert.Throws<DomainException>(() => image.EnsureUsableBy(ImageOwner.Offer, User));
    }
}