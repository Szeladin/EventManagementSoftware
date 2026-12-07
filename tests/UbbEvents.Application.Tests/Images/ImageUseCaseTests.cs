using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Images;
using UbbEvents.Application.Tests.Accounts;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Images;

namespace UbbEvents.Application.Tests.Images;

public sealed class ImageUseCaseTests
{
    private const string UserId = "author-1";

    private static readonly DateTimeOffset Now = new(2030, 3, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeDatabase database = new();
    private readonly FakeImageProcessor processor = new();
    private readonly FakeImageFiles files = new();
    private readonly FakeImageQueries queries = new();
    private readonly FakeTimeProvider time = new(Now);
    private readonly FakeAccess roles = new();

    public ImageUseCaseTests() =>
        roles.Roles.Add(RoleAccess.Create(Access.RoomKeeper, requiresTwoFactor: false, isScoped: false, [Permissions.ManageLocations]));

    private Task<Result<UploadedImage>> UploadAsync(bool rights = true, int limit = 30, byte[]? content = null) =>
        new UploadImage(database, processor, files, new ImageUploadSettings(limit), Access.As(UserId), time)
            .ExecuteAsync(new MemoryStream(content ?? [1, 2, 3]), ImageOwner.Offer, rights);

    private Task<ImageFile?> GetAsync(Guid id, int width, Actor? actor) =>
        new GetImage(queries, files, roles, Access.Guard(actor)).ExecuteAsync(id, width);

    private StoredImage Store(DateTimeOffset uploadedAt)
    {
        var image = StoredImage.Create(Guid.NewGuid(), ImageOwner.Offer, UserId, true, 1600, 900, 3, ImageSizes.Small, uploadedAt);
        database.Images.Stored.Add(image);
        return image;
    }

    [Fact]
    public async Task UploadedImageIsSavedOnDiskAndRecorded()
    {
        var result = await UploadAsync();

        var image = Assert.Single(database.Images.Stored);
        Assert.Equal((result.Value!.Id, ImageStatus.Uploaded, ImageSizes.Small | ImageSizes.Medium), (image.Id, image.Status, image.Sizes));
        Assert.Equal(2, files.Saved[image.Id].Count);
        Assert.Equal(1, database.Saves);
    }

    [Fact]
    public async Task UploadNeedsTheRightsStatement()
    {
        var result = await UploadAsync(rights: false);

        Assert.Equal(DomainErrors.ImageRightsRequired, result.Error);
        Assert.Empty(files.Saved);
    }

    [Fact]
    public async Task UploadsAboveTheHourlyLimitAreRejected()
    {
        Store(Now.AddMinutes(-10));

        var result = await UploadAsync(limit: 1);

        Assert.Equal(AppErrors.ImageUploadLimit, result.Error);
    }

    [Fact]
    public async Task TooLargeFileIsRejectedBeforeProcessing()
    {
        var result = await UploadAsync(content: new byte[ImageRules.MaxBytes + 1]);

        Assert.Equal(AppErrors.ImageTooLarge, result.Error);
    }

    [Fact]
    public async Task ProcessingErrorComesBackAsItsCode()
    {
        processor.Error = DomainErrors.ImageTooSmall;

        var result = await UploadAsync();

        Assert.Equal(DomainErrors.ImageTooSmall, result.Error);
        Assert.Empty(database.Images.Stored);
    }

    [Fact]
    public async Task FailedSaveRemovesTheFiles()
    {
        database.NextSave = Result.Fail(AppErrors.Concurrency);

        var result = await UploadAsync();

        Assert.False(result.Succeeded);
        Assert.Equal(files.Saved.Keys, files.Deleted);
    }

    [Fact]
    public async Task PublicImageIsServedToEveryoneAndPrivateOnlyToItsAuthor()
    {
        var uploaded = (await UploadAsync()).Value!.Id;
        var hidden = (await UploadAsync()).Value!.Id;
        queries.Access[uploaded] = new ImageAccess(IsPublic: true, UserId, ImageSizes.Small | ImageSizes.Medium);
        queries.Access[hidden] = new ImageAccess(IsPublic: false, UserId, ImageSizes.Small | ImageSizes.Medium);

        Assert.True((await GetAsync(uploaded, ImageRules.SmallWidth, null))!.IsPublic);
        Assert.Null(await GetAsync(hidden, ImageRules.SmallWidth, null));
        Assert.Null(await GetAsync(hidden, ImageRules.SmallWidth, Access.User));
        Assert.NotNull(await GetAsync(hidden, ImageRules.SmallWidth, Access.User with { UserId = UserId }));
        Assert.NotNull(await GetAsync(hidden, ImageRules.SmallWidth, Access.Keeper));
    }

    [Fact]
    public async Task MissingSizeFallsBackToTheNearestSmallerAndUnknownWidthIsNotFound()
    {
        var id = (await UploadAsync()).Value!.Id;
        queries.Access[id] = new ImageAccess(IsPublic: true, UserId, ImageSizes.Small | ImageSizes.Medium);

        var large = await GetAsync(id, ImageRules.LargeWidth, null);

        Assert.Equal(1, large!.Content.Length);
        Assert.Null(await GetAsync(id, 500, null));
    }

    [Fact]
    public async Task CleanupRemovesOldUnusedImagesThenTheirFiles()
    {
        var old = Store(Now.AddDays(-2));
        var used = Store(Now.AddDays(-2));
        Store(Now.AddHours(-1));
        database.Images.Used.Add(used.Id);

        var removed = await new CleanupImages(database, files, time, Access.System).ExecuteAsync();

        Assert.Equal(1, removed);
        Assert.Equal(old, Assert.Single(database.Images.Removed));
        Assert.Equal([old.Id], files.Deleted);
    }
}