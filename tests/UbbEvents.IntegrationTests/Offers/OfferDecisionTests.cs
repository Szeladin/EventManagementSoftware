using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Common;
using UbbEvents.Application.Offers;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Offers;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Offers;

[Collection(DatabaseCollection.Name)]
public sealed class OfferDecisionTests(DatabaseFixture fixture)
{
    private Task<AppDbContext> DbAsync() => fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    private async Task<T> AsAdminAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        return await action(scope.ServiceProvider);
    }

    private async Task<(Offer Offer, string AuthorEmail)> ArrangeAsync()
    {
        await using var db = await DbAsync();
        var email = $"{Guid.NewGuid():N}@test.local";
        var author = TestUsers.Add(db, "Ewa", "Autorka", email);
        var (edition, mainEvent) = await TestData.EditionAsync(db);
        var today = TestClock.Today;
        edition.SetTimeWindow(TimeWindowKind.Approval, today.AddDays(-10), today.AddDays(10));
        var type = await db.ActivityTypes.SingleAsync(t => t.NamePl == "Warsztat");
        var content = new OfferContent(
            mainEvent.Id, type.Id, null, (await db.ScienceFields.OrderBy(x => x.Id).FirstAsync()).Id, (await db.TargetGroups.OrderBy(x => x.Id).FirstAsync()).Id,
            "Druk 3D", "Opis.", 90, 1, 20, null, null);
        var offer = Offer.Create(author.Id, content, type, [new OfferLeaderData(null, "Ewa", "Autorka", email)], [], TestData.Now);
        offer.Submit(type, author.Id, TestData.Now);
        db.Offers.Add(offer);
        await db.SaveChangesAsync();
        return (offer, email);
    }

    [LocalDbFact]
    public async Task AcceptanceIsSavedWithTheEmailToTheAuthor()
    {
        var (offer, email) = await ArrangeAsync();
        var opened = (await AsAdminAsync(s => s.GetRequiredService<GetOfferForReview>().ExecuteAsync(offer.Id)))!;

        var result = await AsAdminAsync(s => s.GetRequiredService<DecideOffer>().ExecuteAsync(
            new DecisionInput(offer.Id, opened.Review.Offer.RowVersion, OfferDecision.Accept, "Świetny pomysł.")));

        Assert.True(result.Succeeded);
        await using var db = await DbAsync();
        var saved = await db.Offers.AsNoTracking().SingleAsync(o => o.Id == offer.Id);
        Assert.Equal((OfferStatus.Accepted, "Świetny pomysł."), (saved.Status, saved.DecisionNote));
        var message = await db.OutgoingEmails.AsNoTracking().SingleAsync(e => e.To == email);
        Assert.StartsWith(EmailKinds.OfferAccepted, message.Subject, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task DecisionOnVersionChangedMeanwhileIsRejected()
    {
        var (offer, _) = await ArrangeAsync();
        var version = (await AsAdminAsync(s => s.GetRequiredService<GetOfferForReview>().ExecuteAsync(offer.Id)))!.Review.Offer.RowVersion;
        await using (var db = await DbAsync())
        {
            await db.Offers.Where(o => o.Id == offer.Id).ExecuteUpdateAsync(s => s.SetProperty(o => o.MaterialsNote, "Zmiana autora"));
        }

        var decided = await AsAdminAsync(s => s.GetRequiredService<DecideOffer>().ExecuteAsync(
            new DecisionInput(offer.Id, version, OfferDecision.Reject, "Poza tematem.")));

        Assert.Equal(AppErrors.Concurrency, decided.Error);
    }

    [LocalDbFact]
    public async Task SelectedOffersAreAcceptedAtOnce()
    {
        var (first, _) = await ArrangeAsync();
        var (second, _) = await ArrangeAsync();
        var listed = await AsAdminAsync(s => s.GetRequiredService<ListOffersForReview>().ExecuteAsync(
            new OfferReviewFilter(Worklist: OfferWorklist.ToDecide, AllEditions: true), 0, 100));
        var items = listed.Items.Where(i => i.Id == first.Id || i.Id == second.Id).Select(i => new BulkAcceptItem(i.Id, i.UpdatedAt)).ToList();

        var result = (await AsAdminAsync(s => s.GetRequiredService<AcceptOffers>().ExecuteAsync(items))).Value!;

        Assert.Equal((2, 0), (result.Accepted, result.Skipped.Count));
        await using var db = await DbAsync();
        Assert.Equal(2, await db.Offers.CountAsync(o => (o.Id == first.Id || o.Id == second.Id) && o.Status == OfferStatus.Accepted));
    }
}