using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Images;
using UbbEvents.Application.Common;
using UbbEvents.Application.Offers;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Images;
using UbbEvents.Domain.Offers;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Offers;

[Collection(DatabaseCollection.Name)]
public sealed class OfferChangeDecisionTests(DatabaseFixture fixture)
{
    private Task<AppDbContext> DbAsync() => fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    private async Task<T> RunAsync<T>(string? userId, Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin(userId);
        return await action(scope.ServiceProvider);
    }

    private async Task<(Offer Offer, string AuthorId, Guid? ImageId)> ArrangeAsync(bool withImage = false)
    {
        await using var db = await DbAsync();
        var email = $"{Guid.NewGuid():N}@test.local";
        var author = TestUsers.Add(db, "Ewa", "Autorka", email);
        Guid? imageId = null;
        if (withImage)
        {
            var image = StoredImage.Create(Guid.NewGuid(), ImageOwner.Offer, author.Id, true, 1600, 900, 3, ImageSizes.Small, TestData.Now);
            image.MarkAttached();
            db.StoredImages.Add(image);
            imageId = image.Id;
        }

        var (_, mainEvent) = await TestData.EditionAsync(db);
        var type = await db.ActivityTypes.SingleAsync(t => t.NamePl == "Warsztat");
        var content = new OfferContent(
            mainEvent.Id, type.Id, null, (await db.ScienceFields.OrderBy(x => x.Id).FirstAsync()).Id, (await db.TargetGroups.OrderBy(x => x.Id).FirstAsync()).Id,
            "Druk 3D", "Opis.", 90, 1, 20, null, null, imageId);
        var offer = Offer.Create(author.Id, content, type, [new OfferLeaderData(null, "Ewa", "Autorka", email)], [], TestData.Now);
        offer.Submit(type, author.Id, TestData.Now);
        offer.Decide(OfferDecision.Accept, null, "coordinator-1", TestData.Now);
        db.Offers.Add(offer);
        await db.SaveChangesAsync();
        return (offer, author.Id, imageId);
    }

    [LocalDbFact]
    public async Task AuthorProposalAcceptedByCoordinatorChangesTheOffer()
    {
        var (offer, author, _) = await ArrangeAsync();
        var mine = (await RunAsync(author, s => s.GetRequiredService<GetMyOffer>().ExecuteAsync(offer.Id)))!.Offer;
        await RunAsync(author, s => s.GetRequiredService<ReviseOffer>().ExecuteAsync(new OfferInput(
            offer.Id, mine.RowVersion, mine.Content with { Title = "Druk 3D od podstaw" }, mine.Leaders, mine.Equipment)));
        var review = (await RunAsync(null, s => s.GetRequiredService<GetOfferForReview>().ExecuteAsync(offer.Id)))!;

        var result = await RunAsync(null, s => s.GetRequiredService<DecideOfferChange>().ExecuteAsync(
            new ChangeDecisionInput(offer.Id, review.Review.Offer.RowVersion, Accept: true, "Zgoda.")));

        Assert.True(review.CanDecideChange);
        Assert.True(result.Succeeded);
        await using var db = await DbAsync();
        Assert.Equal("Druk 3D od podstaw", (await db.Offers.AsNoTracking().SingleAsync(o => o.Id == offer.Id)).Title);
        Assert.Equal(OfferChangeStatus.Accepted, (await db.OfferChangeRequests.AsNoTracking().SingleAsync(r => r.OfferId == offer.Id)).Status);
    }

    private async Task<string> ReviewVersionAsync(int offerId) =>
        (await RunAsync(null, s => s.GetRequiredService<GetOfferForReview>().ExecuteAsync(offerId)))!.Review.Offer.RowVersion;

    private async Task<OfferChangeDecision> AcceptAsync(int offerId)
    {
        var version = await ReviewVersionAsync(offerId);
        return await RunAsync(null, s => s.GetRequiredService<DecideOfferChange>().ExecuteAsync(
            new ChangeDecisionInput(offerId, version, Accept: true, null)));
    }

    [LocalDbFact]
    public async Task DescriptionAndLeaderNameWaitForDecisionAndAreThenSaved()
    {
        var (offer, author, _) = await ArrangeAsync();
        var mine = (await RunAsync(author, s => s.GetRequiredService<GetMyOffer>().ExecuteAsync(offer.Id)))!.Offer;
        await RunAsync(author, s => s.GetRequiredService<ReviseOffer>().ExecuteAsync(new OfferInput(
            offer.Id, mine.RowVersion, mine.Content with { Description = "Nowy opis." },
            [mine.Leaders[0] with { LastName = "Autorska" }], mine.Equipment)));

        await using var db = await DbAsync();
        var before = await db.Offers.AsNoTracking().Include(o => o.Leaders).SingleAsync(o => o.Id == offer.Id);
        Assert.Equal(("Opis.", "Autorka"), (before.Description, before.Leaders.Single().LastName));
        var pending = (await RunAsync(author, s => s.GetRequiredService<GetMyOffer>().ExecuteAsync(offer.Id)))!.Offer.PendingChange!;
        Assert.Equal([OfferFields.Description, OfferFields.Leaders], pending.Fields);

        Assert.True((await AcceptAsync(offer.Id)).Succeeded);

        var after = await db.Offers.AsNoTracking().Include(o => o.Leaders).SingleAsync(o => o.Id == offer.Id);
        Assert.Equal(("Nowy opis.", "Autorska"), (after.Description, after.Leaders.Single().LastName));
    }

    [LocalDbFact]
    public async Task ProposalStoredBeforeTheRuleChangedIsStillAccepted()
    {
        var (offer, author, _) = await ArrangeAsync();
        var mine = (await RunAsync(author, s => s.GetRequiredService<GetMyOffer>().ExecuteAsync(offer.Id)))!.Offer;
        await RunAsync(author, s => s.GetRequiredService<ReviseOffer>().ExecuteAsync(new OfferInput(
            offer.Id, mine.RowVersion, mine.Content with { Title = "Druk 3D od podstaw" }, mine.Leaders, mine.Equipment)));
        await using var db = await DbAsync();
        await db.Database.ExecuteSqlAsync(
            $"UPDATE OfferChangeRequests SET ProposedValues = JSON_MODIFY(JSON_MODIFY(JSON_MODIFY(ProposedValues, '$.Description', NULL), '$.ScienceFieldId', NULL), '$.TargetGroupId', NULL) WHERE OfferId = {offer.Id}");
        var stored = await db.OfferChangeRequests.AsNoTracking().SingleAsync(r => r.OfferId == offer.Id);
        Assert.Null(stored.Proposed.Description);

        Assert.True((await AcceptAsync(offer.Id)).Succeeded);

        var saved = await db.Offers.AsNoTracking().SingleAsync(o => o.Id == offer.Id);
        Assert.Equal(("Druk 3D od podstaw", "Opis."), (saved.Title, saved.Description));
        Assert.NotNull(saved.ScienceFieldId);
    }

    [LocalDbFact]
    public async Task ProposalWithDeletedScienceFieldIsExplained()
    {
        var (offer, author, _) = await ArrangeAsync();
        await using var db = await DbAsync();
        var field = DictionaryEntry.Create(DictionaryKind.ScienceField, "Dziedzina " + Guid.NewGuid().ToString("N")[..8], null, 10);
        db.Add(field);
        await db.SaveChangesAsync();
        var mine = (await RunAsync(author, s => s.GetRequiredService<GetMyOffer>().ExecuteAsync(offer.Id)))!.Offer;
        Assert.True((await RunAsync(author, s => s.GetRequiredService<ReviseOffer>().ExecuteAsync(new OfferInput(
            offer.Id, mine.RowVersion, mine.Content with { ScienceFieldId = field.Id }, mine.Leaders, mine.Equipment)))).Succeeded);
        db.Remove(field);
        await db.SaveChangesAsync();

        Assert.Equal(AppErrors.ProposedOptionDeleted, (await AcceptAsync(offer.Id)).Error);
        Assert.True(await db.OfferChangeRequests.AnyAsync(r => r.OfferId == offer.Id && r.Status == OfferChangeStatus.Pending));
    }

    [LocalDbFact]
    public async Task RemovedImageIsNoLongerServed()
    {
        var (offer, _, imageId) = await ArrangeAsync(withImage: true);

        var result = await RunAsync(null, s => s.GetRequiredService<RemoveOfferImage>().ExecuteAsync(
            new ImageRemovalInput(offer.Id, "Zdjęcie przedstawia dzieci bez zgody.")));

        Assert.True(result.Succeeded);
        await using var db = await DbAsync();
        Assert.Null((await db.Offers.AsNoTracking().SingleAsync(o => o.Id == offer.Id)).ImageId);
        Assert.Equal(ImageStatus.Removed, (await db.StoredImages.AsNoTracking().SingleAsync(i => i.Id == imageId)).Status);
        Assert.Null(await fixture.Services.GetRequiredService<IImageQueries>().AccessAsync(imageId!.Value));
    }
}