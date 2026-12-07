using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Globalization;
using UbbEvents.Application.Offers;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Audit;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Offers;

[Collection(DatabaseCollection.Name)]
public sealed class OfferReviewQueriesTests(DatabaseFixture fixture)
{
    private static readonly DateOnly Today = new(2030, 3, 1);

    private IOfferReviewQueries Queries => fixture.Services.GetRequiredService<IOfferReviewQueries>();

    private Task<AppDbContext> DbAsync() => fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    private static OfferReviewAccess Scoped(string permission, params CoordinatorScope[] scopes) =>
        OfferReviewAccess.From([RoleAccess.Create("Koordynator testowy", false, isScoped: true, [permission])], false, scopes);

    private static async Task<string> UserAsync(AppDbContext db, string firstName)
    {
        var user = TestUsers.Add(db, firstName, "Testowa");
        await db.SaveChangesAsync();
        return user.Id;
    }

    private async Task<(MainEvent MainEvent, Offer Submitted, Offer Draft, Offer Other, string AuthorId)> ArrangeAsync()
    {
        await using var db = await DbAsync();
        var author = await UserAsync(db, "Ewa");
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (_, otherEvent) = await TestData.EditionAsync(db);
        var type = await db.ActivityTypes.SingleAsync(t => t.NamePl == "Warsztat");
        var field = await db.ScienceFields.OrderBy(x => x.Id).FirstAsync();
        var group = await db.TargetGroups.OrderBy(x => x.Id).FirstAsync();
        Offer Create(MainEvent target, string title, bool submit)
        {
            var content = new OfferContent(target.Id, type.Id, null, field.Id, group.Id, title, "Opis.", 90, 1, 20, null, null);
            var offer = Offer.Create(author, content, type, [new OfferLeaderData(null, "Jan", "Kowal", "jan@example.com")], [], TestData.Now);
            if (submit)
            {
                offer.Submit(type, author, TestData.Now);
            }

            db.Offers.Add(offer);
            return offer;
        }

        var submitted = Create(mainEvent, "Wysłana", submit: true);
        var draft = Create(mainEvent, "Szkic", submit: false);
        var other = Create(otherEvent, "Inne wydarzenie", submit: true);
        await db.SaveChangesAsync();
        return (mainEvent, submitted, draft, other, author);
    }

    [LocalDbFact]
    public async Task CoordinatorSeesOnlySubmittedOffersOfOwnEvent()
    {
        var (mainEvent, submitted, draft, other, _) = await ArrangeAsync();
        CoordinatorScope scope;
        await using (var db = await DbAsync())
        {
            scope = CoordinatorScope.ForMainEvent(await UserAsync(db, "Koordynator"), mainEvent.Id);
            db.CoordinatorScopes.Add(scope);
            await db.SaveChangesAsync();
        }

        var access = Scoped(Permissions.DecideOffers, scope);
        var coordinator = scope.UserId;

        var page = await Queries.ListAsync(access, coordinator, new OfferReviewFilter(AllEditions: true), 0, 100, Today);

        var item = Assert.Single(page.Items);
        Assert.Equal((submitted.Id, "Ewa Testowa"), (item.Id, item.AuthorName));
        Assert.DoesNotContain(page.Items, i => i.Id == draft.Id || i.Id == other.Id);
    }

    [LocalDbFact]
    public async Task ExportHasTheSameOffersAsTheListAndTheirLeaders()
    {
        var (mainEvent, submitted, draft, other, author) = await ArrangeAsync();
        CoordinatorScope scope;
        await using (var db = await DbAsync())
        {
            scope = CoordinatorScope.ForMainEvent(await UserAsync(db, "Koordynator"), mainEvent.Id);
            db.CoordinatorScopes.Add(scope);
            await db.SaveChangesAsync();
        }

        var access = Scoped(Permissions.DecideOffers, scope);
        var filter = new OfferReviewFilter(AllEditions: true);

        var page = await Queries.ListAsync(access, scope.UserId, filter, 0, 100, Today);
        var export = await Queries.ExportAsync(access, scope.UserId, filter, Today);

        Assert.Equal(page.Items.Select(i => i.Id), export.Offers.Select(o => o.Id));
        var row = Assert.Single(export.Offers);
        Assert.Equal((submitted.Id, "Wysłana", "Ewa Testowa", 90, 20), (row.Id, row.Title, row.AuthorName, row.DurationMinutes, row.MaxParticipants));
        Assert.NotNull(row.AuthorEmail);
        var leader = Assert.Single(export.Leaders);
        Assert.Equal((submitted.Id, "Wysłana", "Jan", "Kowal", "jan@example.com"), (leader.OfferId, leader.Title, leader.FirstName, leader.LastName, leader.Email));
        Assert.DoesNotContain(export.Offers, o => o.Id == draft.Id || o.Id == other.Id);
        Assert.NotEqual(author, scope.UserId);
        Assert.Empty((await Queries.ExportAsync(access, scope.UserId, filter with { Status = OfferStatus.Accepted }, Today)).Offers);
    }

    [LocalDbFact]
    public async Task SelectedOffersAreTheOnlyOnesListed()
    {
        var (_, submitted, _, other, _) = await ArrangeAsync();
        var access = OfferReviewAccess.From([RoleAccess.Create("Główny", false, isScoped: false, [Permissions.DecideOffers])], false, []);

        var page = await Queries.ListAsync(access, "kto-inny", new OfferReviewFilter(AllEditions: true, Ids: [submitted.Id, other.Id]), 0, 100, Today);

        Assert.Equal(new[] { submitted.Id, other.Id }.Order(), page.Items.Select(i => i.Id).Order());
    }

    [LocalDbFact]
    public async Task EquipmentHasItemsOfApprovedOffersAndTotalsPerEvent()
    {
        var reviewer = "koordynator-sprzetu";
        int accepted, notesOnly, waiting, mainEventId;
        await using (var db = await DbAsync())
        {
            var author = await UserAsync(db, "Ola");
            var (_, mainEvent) = await TestData.EditionAsync(db);
            mainEventId = mainEvent.Id;
            var type = await db.ActivityTypes.SingleAsync(t => t.NamePl == "Warsztat");
            var kinds = await db.EquipmentTypes.OrderBy(e => e.Id).Take(2).ToListAsync();
            var field = await db.ScienceFields.OrderBy(x => x.Id).FirstAsync();
            var group = await db.TargetGroups.OrderBy(x => x.Id).FirstAsync();
            Offer Create(string title, string? materials, OfferEquipmentData[] equipment, bool accept)
            {
                var content = new OfferContent(mainEvent.Id, type.Id, null, field.Id, group.Id, title, "Opis.", 60, 1, 20, null, materials);
                var offer = Offer.Create(author, content, type, [new OfferLeaderData(null, "Jan", "Kowal", "jan@example.com")], equipment, TestData.Now);
                offer.Submit(type, author, TestData.Now);
                if (accept)
                {
                    offer.Decide(OfferDecision.Accept, null, reviewer, TestData.Now);
                }

                db.Offers.Add(offer);
                return offer;
            }

            var a = Create("Sprzęt A", "Kartki A4", [new(kinds[0].Id, 2), new(kinds[1].Id, 1)], accept: true);
            var b = Create("Same materiały", "Nożyczki", [], accept: true);
            var c = Create("Sprzęt B", null, [new(kinds[0].Id, 3)], accept: true);
            var d = Create("Czeka", null, [new(kinds[0].Id, 5)], accept: false);
            await db.SaveChangesAsync();
            (accepted, notesOnly, waiting) = (a.Id, b.Id, d.Id);
        }

        var access = OfferReviewAccess.From([RoleAccess.Create("Główny", false, isScoped: false, [Permissions.DecideOffers])], false, []);
        int editionId;
        await using (var db = await DbAsync())
        {
            editionId = await db.Set<MainEvent>().Where(m => m.Id == mainEventId).Select(m => m.EditionId).SingleAsync();
        }

        var export = await Queries.EquipmentAsync(access, reviewer, new OfferReviewFilter(EditionId: editionId), Today);

        Assert.DoesNotContain(export.Items, i => i.OfferId == waiting);
        Assert.Equal(2, export.Items.Count(i => i.OfferId == accepted));
        var onlyNotes = Assert.Single(export.Items, i => i.OfferId == notesOnly);
        Assert.Equal((null, null, "Nożyczki"), (onlyNotes.EquipmentNamePl, onlyNotes.Quantity, onlyNotes.MaterialsNote));
        Assert.Equal([(5, 2), (1, 1)], export.Totals.OrderByDescending(t => t.Quantity).Select(t => (t.Quantity, t.Offers)));
    }

    [LocalDbFact]
    public async Task DecisionQueueSkipsOwnOffers()
    {
        var (mainEvent, submitted, _, _, author) = await ArrangeAsync();
        await using (var db = await DbAsync())
        {
            db.CoordinatorScopes.Add(CoordinatorScope.ForMainEvent(author, mainEvent.Id));
            await db.SaveChangesAsync();
        }

        var access = Scoped(Permissions.DecideOffers, CoordinatorScope.ForMainEvent(author, mainEvent.Id));
        var all = await Queries.ListAsync(access, author, new OfferReviewFilter(AllEditions: true), 0, 100, Today);
        var queue = await Queries.ListAsync(
            access, author, new OfferReviewFilter(Worklist: OfferWorklist.ToDecide, AllEditions: true), 0, 100, Today);

        Assert.Contains(all.Items, i => i.Id == submitted.Id);
        Assert.DoesNotContain(queue.Items, i => i.Id == submitted.Id);
    }

    [LocalDbFact]
    public async Task AdministratorFindsOwnOfferInQueueAndItsHistoryShowsOwnReview()
    {
        var (_, submitted, _, _, author) = await ArrangeAsync();
        var admin = OfferReviewAccess.From([RoleAccess.Create(BuiltInRoles.Admin, true, false, [])], true, []);
        var queue = await Queries.ListAsync(
            admin, author, new OfferReviewFilter(Worklist: OfferWorklist.ToDecide, AllEditions: true), 0, 100, Today);
        Assert.Contains(queue.Items, i => i.Id == submitted.Id);

        await using (var db = await DbAsync())
        {
            var offer = await db.Offers.Include(o => o.History).SingleAsync(o => o.Id == submitted.Id);
            offer.Decide(OfferDecision.Accept, null, author, TestData.Now, ownAllowed: true);
            await db.SaveChangesAsync();
        }

        var history = (await Queries.GetAsync(submitted.Id, Today))!.Offer.History;
        Assert.Equal(
            [(OfferHistoryAction.Created, false), (OfferHistoryAction.Submitted, false), (OfferHistoryAction.Accepted, true)],
            history.Select(h => (h.Action, h.OwnReview)));
    }

    [LocalDbFact]
    public async Task FinishedEditionsAreHiddenUntilAllEditionsAreShown()
    {
        var (_, submitted, _, _, _) = await ArrangeAsync();
        var access = OfferReviewAccess.From([RoleAccess.Create(BuiltInRoles.Admin, true, false, [])], true, []);
        var afterFestival = TestData.LastDay.AddDays(1);

        var current = await Queries.ListAsync(access, "admin", new OfferReviewFilter(), 0, 100, afterFestival);
        var all = await Queries.ListAsync(access, "admin", new OfferReviewFilter(AllEditions: true), 0, 100, afterFestival);

        Assert.DoesNotContain(current.Items, i => i.Id == submitted.Id);
        Assert.Contains(all.Items, i => i.Id == submitted.Id);
    }

    [LocalDbFact]
    public async Task MainEventFilterShowsOnlyItsOffersAlsoOfFinishedEdition()
    {
        var (mainEvent, submitted, _, other, _) = await ArrangeAsync();
        var access = OfferReviewAccess.From([RoleAccess.Create(BuiltInRoles.Admin, true, false, [])], true, []);
        var filter = new OfferReviewFilter(MainEventId: mainEvent.Id);

        var page = await Queries.ListAsync(access, "admin", filter, 0, 100, TestData.LastDay.AddDays(1));
        var options = await Queries.OptionsAsync();

        Assert.Equal([submitted.Id], page.Items.Select(i => i.Id));
        Assert.Equal([submitted.Id], (await Queries.ExportAsync(access, "admin", filter, Today)).Offers.Select(o => o.Id));
        Assert.Empty((await Queries.ListAsync(
            access, "admin", filter with { EditionId = (await EditionOfAsync(other)) }, 0, 100, Today)).Items);
        var option = Assert.Single(options.MainEvents, m => m.Id == mainEvent.Id);
        Assert.Equal((mainEvent.EditionId, "Piknik"), (option.EditionId, option.NamePl));
    }

    private async Task<int> EditionOfAsync(Offer offer)
    {
        await using var db = await DbAsync();
        return await db.Set<MainEvent>().Where(m => m.Id == offer.MainEventId).Select(m => m.EditionId).SingleAsync();
    }

    [LocalDbFact]
    public async Task AdministratorOpensOfferWithAuthorAndReadIsRecorded()
    {
        var (_, submitted, _, _, author) = await ArrangeAsync();

        await using var scope = fixture.Services.CreateAsyncScope();
        OfferForReview? offer;
        using (TestActors.AsAdmin())
        {
            offer = await scope.ServiceProvider.GetRequiredService<GetOfferForReview>().ExecuteAsync(submitted.Id);
        }

        Assert.Equal(("Ewa Testowa", false), (offer!.Review.AuthorName, offer.IsOwn));
        Assert.Equal("Jan", Assert.Single(offer.Review.Offer.Leaders).FirstName);
        Assert.Equal("Ewa Testowa", offer.Review.Names[author]);
        await using var db = await DbAsync();
        Assert.True(await db.AuditEntries.AnyAsync(e =>
            e.Action == AuditAction.ReadPersonalData && e.EntityType == "Offer" && e.EntityId == submitted.Id.ToString(CultureInfo.InvariantCulture)));
    }
}