using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Common;
using UbbEvents.Application.Images;
using UbbEvents.Application.Persistence;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Images;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Images;

[Collection(DatabaseCollection.Name)]
public sealed class ImageStoreTests(DatabaseFixture fixture)
{
    private static readonly DateTimeOffset Old = TestClock.Now.AddDays(-2);

    private Task<AppDbContext> DbAsync() => fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    private static StoredImage Image(ImageOwner owner = ImageOwner.Edition) =>
        StoredImage.Create(Guid.NewGuid(), owner, "uploader-1", true, 1600, 900, 100, ImageSizes.Small | ImageSizes.Medium, Old);

    [LocalDbFact]
    public async Task OnlyImagesWithoutAnyReferenceAreUnused()
    {
        var (unused, cover, proposed) = (Image(), Image(), Image(ImageOwner.Offer));
        await using (var db = await DbAsync())
        {
            var (edition, mainEvent) = await TestData.EditionAsync(db);
            var offer = await TestData.AcceptedOfferAsync(db, mainEvent);
            db.StoredImages.AddRange(unused, cover, proposed);
            edition.SetImage(cover.Id);
            var change = new OfferChange(offer.Title, 90, 2, 20, null, null, [], [], proposed.Id);
            db.OfferChangeRequests.Add(OfferChangeRequest.Create(offer.Id, offer.AuthorId!, change, TestData.Now));
            await db.SaveChangesAsync();
        }

        await using var work = await fixture.Services.GetRequiredService<IUnitOfWorkFactory>().BeginAsync();
        var found = await work.Images.UnusedAsync(TestClock.Now.AddDays(-1), 1000);

        Assert.Contains(found, i => i.Id == unused.Id);
        Assert.DoesNotContain(found, i => i.Id == cover.Id || i.Id == proposed.Id);
    }

    [LocalDbFact]
    public async Task ImagesFromProposalsDoNotUseUpTheBatch()
    {
        StoredImage Uploaded(int daysAgo) => StoredImage.Create(
            Guid.NewGuid(), ImageOwner.Offer, "uploader-1", true, 1600, 900, 100, ImageSizes.Small, TestClock.Now.AddYears(-20).AddDays(-daysAgo));
        var (proposed, unused) = (Uploaded(2), Uploaded(1));
        await using (var db = await DbAsync())
        {
            var (_, mainEvent) = await TestData.EditionAsync(db);
            var offer = await TestData.AcceptedOfferAsync(db, mainEvent);
            db.StoredImages.AddRange(proposed, unused);
            var change = new OfferChange(offer.Title, 90, 2, 20, null, null, [], [], proposed.Id);
            db.OfferChangeRequests.Add(OfferChangeRequest.Create(offer.Id, offer.AuthorId!, change, TestData.Now));
            await db.SaveChangesAsync();
        }

        await using var work = await fixture.Services.GetRequiredService<IUnitOfWorkFactory>().BeginAsync();
        var found = await work.Images.UnusedAsync(TestClock.Now.AddYears(-19), 1);

        Assert.Equal(unused.Id, Assert.Single(found).Id);
    }

    [LocalDbFact]
    public async Task MissingImageIsRejectedAndUsedImageCannotBeDeleted()
    {
        foreach (var target in new[] { "edition", "event", "offer", "path" })
        {
            await CheckLinkAsync(target);
        }
    }

    private async Task CheckLinkAsync(string target)
    {
        var image = Image();
        int id;
        await using (var db = await DbAsync())
        {
            var (edition, mainEvent) = await TestData.EditionAsync(db);
            var offer = await TestData.AcceptedOfferAsync(db, mainEvent);
            var slot = await TestData.SlotAsync(db, offer, mainEvent, capacity: 20);
            var path = EducationPath.Create(
                mainEvent, new PathDetails("Ścieżka", null, null, null, TestData.FirstDay, "Hol", null, PathMode.Limited, 10, ReservationKinds.All),
                [PathTerm.From(slot, mainEvent.Id)]);
            db.Paths.Add(path);
            db.StoredImages.Add(image);
            await db.SaveChangesAsync();
            id = target switch { "edition" => edition.Id, "event" => mainEvent.Id, "offer" => offer.Id, _ => path.Id };
        }

        Assert.Equal(DomainErrors.ImageUnavailable, (await LinkAsync(target, id, Guid.NewGuid())).Error);
        Assert.True((await LinkAsync(target, id, image.Id)).Succeeded);

        await using var work = await fixture.Services.GetRequiredService<IUnitOfWorkFactory>().BeginAsync();
        work.Images.Remove((await work.Images.FindAsync(image.Id))!);
        Assert.Equal(AppErrors.InUse, (await work.SaveAsync()).Error);
    }

    private async Task<Result> LinkAsync(string target, int id, Guid imageId)
    {
        await using var db = await DbAsync();
        object entity = target switch
        {
            "edition" => await db.Editions.SingleAsync(e => e.Id == id),
            "event" => await db.Set<MainEvent>().SingleAsync(m => m.Id == id),
            "offer" => await db.Offers.SingleAsync(o => o.Id == id),
            _ => await db.Paths.SingleAsync(p => p.Id == id),
        };
        db.Entry(entity).Property("ImageId").CurrentValue = imageId;
        return await db.TrySaveAsync(default);
    }

    [LocalDbFact]
    public async Task ImageOfPublishedEditionIsPublicAndOfDraftIsNot()
    {
        var (published, draft) = (Image(), Image());
        await using (var db = await DbAsync())
        {
            var (first, _) = await TestData.EditionAsync(db);
            var (second, _) = await TestData.EditionAsync(db);
            db.StoredImages.AddRange(published, draft);
            first.SetImage(published.Id);
            first.Publish();
            second.SetImage(draft.Id);
            await db.SaveChangesAsync();
        }

        var queries = fixture.Services.GetRequiredService<IImageQueries>();

        Assert.True((await queries.AccessAsync(published.Id))!.IsPublic);
        Assert.Equal(("uploader-1", false), ((await queries.AccessAsync(draft.Id))!.UploadedById, (await queries.AccessAsync(draft.Id))!.IsPublic));
        Assert.Null(await queries.AccessAsync(Guid.NewGuid()));
    }
}