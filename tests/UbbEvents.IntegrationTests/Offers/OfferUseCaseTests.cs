using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Common;
using UbbEvents.Application.Offers;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Locations;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Offers;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Offers;

[Collection(DatabaseCollection.Name)]
public sealed class OfferUseCaseTests(DatabaseFixture fixture)
{
    private Task<AppDbContext> DbAsync() => fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    private async Task<T> RunAsync<T>(string userId, Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin(userId);
        return await action(scope.ServiceProvider);
    }

    private async Task<(string AuthorId, MainEvent MainEvent, OfferInput Input)> ArrangeAsync()
    {
        await using var db = await DbAsync();
        var (edition, mainEvent) = await TestData.EditionAsync(db);
        var today = TestClock.Today;
        edition.SetTimeWindow(TimeWindowKind.OfferSubmission, today.AddDays(-10), today.AddDays(10));
        edition.Publish();
        await db.SaveChangesAsync();

        var type = await db.ActivityTypes.SingleAsync(t => t.NamePl == "Warsztat");
        var field = await db.ScienceFields.OrderBy(x => x.Id).FirstAsync();
        var group = await db.TargetGroups.OrderBy(x => x.Id).FirstAsync();
        var equipment = await db.EquipmentTypes.OrderBy(x => x.Id).FirstAsync();
        var content = new OfferContent(
            mainEvent.Id, type.Id, null, field.Id, group.Id, "Oferta " + Guid.NewGuid().ToString("N")[..8], "Opis zajęć.",
            90, 2, 20, null, null);
        var input = new OfferInput(
            null, null, content, [new OfferLeaderData(null, "Anna", "Nowak", "anna.nowak@example.com")], [new OfferEquipmentData(equipment.Id, 2)]);
        return (await TestData.AdminIdAsync(db), mainEvent, input);
    }

    [LocalDbFact]
    public async Task DraftIsListedAndReadWithVersion()
    {
        var (author, _, input) = await ArrangeAsync();

        var id = (await RunAsync(author, s => s.GetRequiredService<SaveOffer>().ExecuteAsync(input))).Value;

        var mine = await RunAsync(author, s => s.GetRequiredService<ListMyOffers>().ExecuteAsync());
        Assert.True(mine.SubmissionOpen);
        Assert.Equal(OfferStatus.Draft, Assert.Single(mine.Offers, o => o.Id == id).Status);
        var offer = (await RunAsync(author, s => s.GetRequiredService<GetMyOffer>().ExecuteAsync(id)))!;
        Assert.Equal((input.Content.Title, true, true), (offer.Offer.Content.Title, offer.CanEdit, offer.CanSubmit));
        Assert.NotEmpty(offer.Offer.RowVersion);
        Assert.Equal("Anna", Assert.Single(offer.Offer.Leaders).FirstName);
    }

    [LocalDbFact]
    public async Task OfferOfAnotherAccountIsNotVisible()
    {
        var (author, _, input) = await ArrangeAsync();
        var id = (await RunAsync(author, s => s.GetRequiredService<SaveOffer>().ExecuteAsync(input))).Value;

        var read = await RunAsync("someone-else", s => s.GetRequiredService<GetMyOffer>().ExecuteAsync(id));
        var cancelled = await RunAsync("someone-else", s => s.GetRequiredService<CancelOffer>().ExecuteAsync(id));

        Assert.Null(read);
        Assert.Equal(AppErrors.NotFound, cancelled.Error);
    }

    [LocalDbFact]
    public async Task OldVersionIsRejectedAfterAnotherSave()
    {
        var (author, _, input) = await ArrangeAsync();
        var id = (await RunAsync(author, s => s.GetRequiredService<SaveOffer>().ExecuteAsync(input))).Value;
        var opened = (await RunAsync(author, s => s.GetRequiredService<GetMyOffer>().ExecuteAsync(id)))!.Offer.RowVersion;
        var edit = input with { Id = id, RowVersion = opened };

        var first = await RunAsync(author, s => s.GetRequiredService<SaveOffer>().ExecuteAsync(edit with { Leaders = [] }));
        var second = await RunAsync(author, s => s.GetRequiredService<SaveOffer>().ExecuteAsync(
            edit with { Content = edit.Content with { Title = "Druga osoba" } }));

        Assert.True(first.Succeeded);
        Assert.Equal(AppErrors.Concurrency, second.Error);
    }

    [LocalDbFact]
    public async Task SubmitWritesHistoryAndQueuesEmail()
    {
        var (author, _, input) = await ArrangeAsync();

        var id = (await RunAsync(author, s => s.GetRequiredService<SubmitOffer>().ExecuteAsync(input))).Value;

        var offer = (await RunAsync(author, s => s.GetRequiredService<GetMyOffer>().ExecuteAsync(id)))!;
        Assert.Equal(OfferStatus.Submitted, offer.Offer.Status);
        Assert.Equal([OfferHistoryAction.Created, OfferHistoryAction.Submitted], offer.Offer.History.Select(h => h.Action));
        await using var db = await DbAsync();
        var email = await db.OutgoingEmails.AsNoTracking().SingleAsync(e => e.Subject.Contains(input.Content.Title));
        Assert.Equal((DatabaseFixture.AdminEmail, EmailStatus.Pending), (email.To, email.Status));
        Assert.StartsWith(EmailKinds.OfferSubmitted, email.Subject, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task CancelDeletesDraftAndCancelsSubmittedOffer()
    {
        var (author, _, input) = await ArrangeAsync();
        var draft = (await RunAsync(author, s => s.GetRequiredService<SaveOffer>().ExecuteAsync(input))).Value;
        var submitted = (await RunAsync(author, s => s.GetRequiredService<SubmitOffer>().ExecuteAsync(input))).Value;

        Assert.True((await RunAsync(author, s => s.GetRequiredService<CancelOffer>().ExecuteAsync(draft))).Succeeded);
        Assert.True((await RunAsync(author, s => s.GetRequiredService<CancelOffer>().ExecuteAsync(submitted))).Succeeded);

        await using var db = await DbAsync();
        Assert.False(await db.Offers.AnyAsync(o => o.Id == draft));
        Assert.Equal(OfferStatus.Cancelled, (await db.Offers.SingleAsync(o => o.Id == submitted)).Status);
    }

    [LocalDbFact]
    public async Task FormOffersOpenEditionsAndTheAuthorAsLeader()
    {
        var (author, mainEvent, _) = await ArrangeAsync();

        var options = await RunAsync(author, s => s.GetRequiredService<GetOfferFormOptions>().ExecuteAsync(null));

        var edition = Assert.Single(options.Editions, e => e.MainEvents.Any(m => m.Id == mainEvent.Id));
        Assert.NotNull(edition.SubmissionClosesOn);
        Assert.Contains(options.ActivityTypes, t => t.NamePl == "Warsztat");
        Assert.NotEmpty(options.Locations);
        Assert.Equal(DatabaseFixture.AdminEmail, options.Self!.Email);
    }

    [LocalDbFact]
    public async Task FormShowsCapacityOfRoomsAndTemporaryPlaces()
    {
        var (author, mainEvent, _) = await ArrangeAsync();
        var name = "Pojemność " + Guid.NewGuid().ToString("N")[..8];
        await using (var db = await DbAsync())
        {
            var buildingId = await db.Buildings.Select(b => b.Id).FirstAsync();
            db.Locations.AddRange(
                Location.CreatePermanent(buildingId, name, 30),
                Location.CreatePermanent(buildingId, name + " bez", null),
                Location.CreateTemporary(mainEvent.EditionId, name + " namiot", 80));
            await db.SaveChangesAsync();
        }

        var options = await RunAsync(author, s => s.GetRequiredService<GetOfferFormOptions>().ExecuteAsync(null));

        Assert.Equal(
            [(name, 30), (name + " bez", (int?)null), (name + " namiot", 80)],
            options.Locations.Where(l => l.Name.StartsWith(name, StringComparison.Ordinal)).Select(l => (l.Name, l.Capacity)));
    }

    [LocalDbFact]
    public async Task AcceptedOfferChangeIsProposedAndWithdrawn()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var accepted = await TestData.AcceptedOfferAsync(db, mainEvent);
        var author = accepted.AuthorId!;
        var opened = (await RunAsync(author, s => s.GetRequiredService<GetMyOffer>().ExecuteAsync(accepted.Id)))!;
        var input = new OfferInput(
            accepted.Id, opened.Offer.RowVersion, opened.Offer.Content with { Title = "Druk 3D od podstaw" },
            opened.Offer.Leaders, opened.Offer.Equipment);

        var revised = await RunAsync(author, s => s.GetRequiredService<ReviseOffer>().ExecuteAsync(input));

        Assert.Equal(OfferRevisionOutcome.ChangeRequested, revised.Value);
        var pending = (await RunAsync(author, s => s.GetRequiredService<GetMyOffer>().ExecuteAsync(accepted.Id)))!;
        Assert.Equal(["Title"], pending.Offer.PendingChange!.Fields);
        Assert.Equal("Drukowanie 3D", pending.Offer.Content.Title);
        Assert.True(pending.CanWithdrawChange);

        Assert.True((await RunAsync(author, s => s.GetRequiredService<WithdrawOfferChange>().ExecuteAsync(accepted.Id))).Succeeded);

        var withdrawn = (await RunAsync(author, s => s.GetRequiredService<GetMyOffer>().ExecuteAsync(accepted.Id)))!;
        Assert.Null(withdrawn.Offer.PendingChange);
        Assert.Equal(
            [OfferHistoryAction.ChangeRequested, OfferHistoryAction.ChangeWithdrawn],
            withdrawn.Offer.History.Select(h => h.Action).Where(a => a is OfferHistoryAction.ChangeRequested or OfferHistoryAction.ChangeWithdrawn));
    }
}