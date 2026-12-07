using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Offers;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Offers;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Offers;

[Collection(DatabaseCollection.Name)]
public sealed class OfferCommentTests(DatabaseFixture fixture)
{
    private Task<AppDbContext> DbAsync() => fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    private async Task<T> RunAsync<T>(string? userId, Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin(userId);
        return await action(scope.ServiceProvider);
    }

    private async Task<(Offer Offer, ApplicationUser Author)> ArrangeAsync()
    {
        await using var db = await DbAsync();
        var email = $"{Guid.NewGuid():N}@test.local";
        var author = TestUsers.Add(db, "Ewa", "Autorka", email);
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var type = await db.ActivityTypes.SingleAsync(t => t.NamePl == "Warsztat");
        var content = new OfferContent(
            mainEvent.Id, type.Id, null, (await db.ScienceFields.OrderBy(x => x.Id).FirstAsync()).Id, (await db.TargetGroups.OrderBy(x => x.Id).FirstAsync()).Id,
            "Robotyka", "Opis.", 90, 1, 20, null, null);
        var offer = Offer.Create(author.Id, content, type, [new OfferLeaderData(null, "Ewa", "Autorka", email)], [], TestData.Now);
        offer.Submit(type, author.Id, TestData.Now);
        db.Offers.Add(offer);
        await db.SaveChangesAsync();
        return (offer, author);
    }

    [LocalDbFact]
    public async Task ConversationIsShownWithNamesAndAuthorReplyWaitsForCoordinator()
    {
        var (offer, author) = await ArrangeAsync();

        var asked = await RunAsync(null, s => s.GetRequiredService<CommentOfferForReview>().ExecuteAsync(offer.Id, "Ile osób zmieści sala?"));
        var replied = await RunAsync(author.Id, s => s.GetRequiredService<CommentMyOffer>().ExecuteAsync(offer.Id, "Do dwudziestu."));

        Assert.True(asked.Succeeded && replied.Succeeded);
        var details = (await RunAsync(null, s => s.GetRequiredService<GetOfferForReview>().ExecuteAsync(offer.Id)))!;
        Assert.Equal([false, true], details.Review.Offer.Comments.Select(c => c.ByOfferAuthor));
        Assert.Equal("Ewa Autorka", details.Review.Offer.Comments[1].AuthorName);
        var waiting = await RunAsync(null, s => s.GetRequiredService<ListOffersForReview>().ExecuteAsync(
            new OfferReviewFilter(Worklist: OfferWorklist.AwaitingReply, AllEditions: true), 0, 100));
        Assert.Contains(waiting.Items, i => i.Id == offer.Id && i.AwaitingReply);
        await using var db = await DbAsync();
        var email = await db.OutgoingEmails.AsNoTracking().SingleAsync(e => e.To == author.Email);
        Assert.StartsWith(EmailKinds.OfferCommented, email.Subject, StringComparison.Ordinal);
    }
}