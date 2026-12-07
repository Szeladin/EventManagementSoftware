using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Common;
using UbbEvents.Application.Editions;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Images;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Tests.Images;

public sealed class ImageAttachmentTests
{
    private const int EventId = 5;
    private const int TypeId = 3;

    private static readonly DateTimeOffset Now = new(2030, 3, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeDatabase database = new();
    private readonly FakeTimeProvider time = new(Now);
    private readonly Edition edition;

    public ImageAttachmentTests()
    {
        edition = Edition.Create("Festiwal Nauki", null, null, null, new(2030, 5, 20), new(2030, 5, 22)).WithId(1);
        edition.AddMainEvent("Piknik", null, null, null, new(2030, 5, 20), new(2030, 5, 22)).WithId(EventId);
        edition.SetTimeWindow(TimeWindowKind.OfferSubmission, new(2030, 2, 1), new(2030, 4, 1));
        edition.Publish();
        database.Editions.Store(1, edition);
        database.Dictionaries.Store(DictionaryKind.ActivityType, TypeId, "Warsztat").WithId(TypeId);
    }

    private StoredImage Upload(ImageOwner owner, string userId)
    {
        var image = StoredImage.Create(Guid.NewGuid(), owner, userId, true, 1600, 900, 3, ImageSizes.Small, Now);
        database.Images.Stored.Add(image);
        return image;
    }

    private Task<Result> SetCoverAsync(Guid? imageId) =>
        new SetEditionImage(database, Access.Guard(Access.Admin)).ExecuteAsync(1, imageId);

    private Task<Result<int>> SaveOfferAsync(Guid? imageId, string userId = "author-1")
    {
        var content = new OfferContent(EventId, TypeId, null, null, null, "Druk 3D", null, null, null, null, null, null, imageId);
        return new SaveOffer(database, Access.As(userId), time).ExecuteAsync(new OfferInput(null, null, content, [], []));
    }

    [Fact]
    public async Task OwnEditionImageBecomesTheCover()
    {
        var image = Upload(ImageOwner.Edition, Access.Admin.UserId);

        Assert.True((await SetCoverAsync(image.Id)).Succeeded);

        Assert.Equal((image.Id, ImageStatus.Attached), (edition.ImageId, image.Status));
    }

    [Fact]
    public async Task ImageOfAnotherKindOrPersonIsNotUsed()
    {
        var offerImage = Upload(ImageOwner.Offer, Access.Admin.UserId);
        var foreign = Upload(ImageOwner.Edition, "someone-else");

        Assert.Equal(DomainErrors.ImageUnavailable, (await SetCoverAsync(offerImage.Id)).Error);
        Assert.Equal(DomainErrors.ImageUnavailable, (await SetCoverAsync(foreign.Id)).Error);
        Assert.Equal(DomainErrors.ImageUnavailable, (await SetCoverAsync(Guid.NewGuid())).Error);
        Assert.Null(edition.ImageId);
    }

    [Fact]
    public async Task CoverIsRemovedWithNull()
    {
        var image = Upload(ImageOwner.Edition, Access.Admin.UserId);
        await SetCoverAsync(image.Id);

        Assert.True((await SetCoverAsync(null)).Succeeded);

        Assert.Null(edition.ImageId);
    }

    [Fact]
    public async Task MainEventImageIsSetOnlyForEventOfTheEdition()
    {
        var image = Upload(ImageOwner.MainEvent, Access.Admin.UserId);
        var useCase = new SetMainEventImage(database, Access.Guard(Access.Admin));

        Assert.Equal(AppErrors.NotFound, (await useCase.ExecuteAsync(1, 99, image.Id)).Error);
        Assert.True((await useCase.ExecuteAsync(1, EventId, image.Id)).Succeeded);

        Assert.Equal(image.Id, edition.MainEvents.Single().ImageId);
    }

    [Fact]
    public async Task OfferKeepsOnlyItsAuthorsOfferImage()
    {
        var own = Upload(ImageOwner.Offer, "author-1");
        var foreign = Upload(ImageOwner.Offer, "someone-else");

        Assert.Equal(DomainErrors.ImageUnavailable, (await SaveOfferAsync(foreign.Id)).Error);
        Assert.True((await SaveOfferAsync(own.Id)).Succeeded);

        Assert.Equal(own.Id, database.Offers.Added.Single().ImageId);
        Assert.Equal(ImageStatus.Attached, own.Status);
    }
}