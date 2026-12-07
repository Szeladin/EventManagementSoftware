using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Offers;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Locations;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Offers;

[Collection(DatabaseCollection.Name)]
public sealed class OfferUsageTests(DatabaseFixture fixture)
{
    private static readonly OfferReviewAccess Everything =
        OfferReviewAccess.From([RoleAccess.Create("Decydujący", false, isScoped: false, [Permissions.DecideOffers])], false, []);

    private static readonly OfferReviewAccess Nothing = OfferReviewAccess.From([], false, []);

    private Task<AppDbContext> DbAsync() => fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    private Task<OfferUsage> UsageAsync(UsageTarget target, OfferReviewAccess access, string userId = "nobody") =>
        fixture.Services.GetRequiredService<IOfferReviewQueries>().UsageAsync(access, userId, target);

    private sealed record Data(
        string AuthorId, Edition Edition, MainEvent MainEvent, Unit Unit, ScienceField Field, TargetGroup Group, ActivityType Type,
        EquipmentType Equipment, Location Room)
    {
        public IReadOnlyList<UsageTarget> Targets =>
        [
            new(DictionaryKind.Unit, Unit.Id), new(DictionaryKind.ScienceField, Field.Id), new(DictionaryKind.TargetGroup, Group.Id),
            new(DictionaryKind.ActivityType, Type.Id), new(DictionaryKind.EquipmentType, Equipment.Id), UsageTarget.Location(Room.Id),
        ];
    }

    private static async Task<Data> ArrangeAsync(AppDbContext db)
    {
        var name = "Użycie " + Guid.NewGuid().ToString("N")[..8];
        var (edition, mainEvent) = await TestData.EditionAsync(db);
        T Entry<T>(DictionaryKind kind) where T : DictionaryEntry => (T)db.Add(DictionaryEntry.Create(kind, name, null, 10)).Entity;
        var building = await db.Buildings.OrderBy(b => b.Id).FirstAsync();
        var room = Location.CreatePermanent(building.Id, name, 30);
        db.Locations.Add(room);
        var author = TestUsers.Add(db, "Ewa", "Testowa");
        var data = new Data(
            author.Id, edition, mainEvent, Entry<Unit>(DictionaryKind.Unit), Entry<ScienceField>(DictionaryKind.ScienceField),
            Entry<TargetGroup>(DictionaryKind.TargetGroup), Entry<ActivityType>(DictionaryKind.ActivityType),
            Entry<EquipmentType>(DictionaryKind.EquipmentType), room);
        await db.SaveChangesAsync();
        return data;
    }

    private static Offer Add(AppDbContext db, Data data, string title, bool submit, bool full = true)
    {
        var content = new OfferContent(
            data.MainEvent.Id, data.Type.Id, data.Unit.Id, data.Field.Id, data.Group.Id, title, "Opis.", 90, 1, 20,
            full ? data.Room.Id : null, null);
        var offer = Offer.Create(
            data.AuthorId, content, data.Type, [new OfferLeaderData(null, "Jan", "Kowal", "jan@example.com")],
            [new OfferEquipmentData(data.Equipment.Id, 2)], TestData.Now);
        if (submit)
        {
            offer.Submit(data.Type, data.AuthorId, TestData.Now);
        }

        db.Offers.Add(offer);
        return offer;
    }

    [LocalDbFact]
    public async Task EveryKindOfUseIsFoundAndDraftsOfOthersAreOnlyCounted()
    {
        await using var db = await DbAsync();
        var data = await ArrangeAsync(db);
        var sent = Add(db, data, "Wysłana", submit: true);
        var draft = Add(db, data, "Szkic", submit: false);
        await db.SaveChangesAsync();

        foreach (var target in data.Targets)
        {
            var reviewer = await UsageAsync(target, Everything);
            var author = await UsageAsync(target, Nothing, data.AuthorId);
            var other = await UsageAsync(target, Nothing);

            var item = Assert.Single(reviewer.Offers);
            Assert.Equal((sent.Id, "Wysłana", OfferStatus.Submitted, data.Edition.NamePl, true), (item.Id, item.Title, item.Status, item.EditionNamePl, item.InReview));
            Assert.Equal((0, 1), (reviewer.MoreOffers, reviewer.HiddenOffers));
            Assert.Equal([(draft.Id, false), (sent.Id, false)], author.Offers.Select(o => (o.Id, o.InReview)));
            Assert.Equal(0, author.HiddenOffers);
            Assert.Empty(other.Offers);
            Assert.Equal((2, true), (other.HiddenOffers, other.IsUsed));
        }
    }

    [LocalDbFact]
    public async Task EachDictionaryLooksAtItsOwnField()
    {
        await using var db = await DbAsync();
        var data = await ArrangeAsync(db);
        Add(db, data, "Wysłana", submit: true);
        await db.SaveChangesAsync();
        await db.Offers.Where(o => o.TargetGroupId == data.Group.Id).ExecuteUpdateAsync(s => s.SetProperty(o => o.TargetGroupId, (int?)null));
        await db.Offers.Where(o => o.UnitId == data.Unit.Id).ExecuteUpdateAsync(s => s.SetProperty(o => o.UnitId, (int?)null));

        Assert.False((await UsageAsync(new UsageTarget(DictionaryKind.TargetGroup, data.Group.Id), Everything)).IsUsed);
        Assert.False((await UsageAsync(new UsageTarget(DictionaryKind.Unit, data.Unit.Id), Everything)).IsUsed);
        Assert.True((await UsageAsync(new UsageTarget(DictionaryKind.ScienceField, data.Field.Id), Everything)).IsUsed);
        Assert.True((await UsageAsync(new UsageTarget(DictionaryKind.ActivityType, data.Type.Id), Everything)).IsUsed);
    }

    [LocalDbFact]
    public async Task UnusedEntriesAndRoomsHaveNoUse()
    {
        await using var db = await DbAsync();
        var data = await ArrangeAsync(db);

        foreach (var target in data.Targets)
        {
            Assert.False((await UsageAsync(target, Everything)).IsUsed);
        }
    }

    [LocalDbFact]
    public async Task RoomShowsItsTermsAlsoWhenTheOfferDidNotAskForIt()
    {
        await using var db = await DbAsync();
        var data = await ArrangeAsync(db);
        var offer = Add(db, data, "Zaplanowana", submit: true, full: false);
        offer.Decide(OfferDecision.Accept, null, "coordinator-1", TestData.Now);
        await db.SaveChangesAsync();
        var day = data.MainEvent.StartDate;
        var later = Slot.Plan(offer, data.MainEvent, new SlotTerm(day, new TimeOnly(14, 0), null, data.Room.Id, 20));
        var first = Slot.Plan(offer, data.MainEvent, new SlotTerm(day, new TimeOnly(10, 0), null, data.Room.Id, 20));
        db.Slots.AddRange(later, first);
        await db.SaveChangesAsync();

        var reviewer = await UsageAsync(UsageTarget.Location(data.Room.Id), Everything);
        var other = await UsageAsync(UsageTarget.Location(data.Room.Id), Nothing);
        var byField = await UsageAsync(new UsageTarget(DictionaryKind.ScienceField, data.Field.Id), Everything);
        var sameNumber = await UsageAsync(new UsageTarget(DictionaryKind.TargetGroup, data.Room.Id), Everything);

        Assert.Equal(0, sameNumber.Terms);
        Assert.Equal(
            [new UsageTerm(day, new TimeOnly(10, 0), first.EndTime, false), new UsageTerm(day, new TimeOnly(14, 0), later.EndTime, false)],
            Assert.Single(reviewer.Offers).Terms);
        Assert.Equal((2, 2, 1), (reviewer.Terms, other.Terms, other.HiddenOffers));
        Assert.Equal((0, 0), (byField.Terms, Assert.Single(byField.Offers).Terms.Count));
    }

    [LocalDbFact]
    public async Task UnitCountsCoordinatorScopesAndLongListIsShortened()
    {
        await using var db = await DbAsync();
        var data = await ArrangeAsync(db);
        var another = await ArrangeAsync(db);
        db.CoordinatorScopes.Add(CoordinatorScope.ForUnit(data.AuthorId, data.Edition.Id, another.Unit.Id));
        db.CoordinatorScopes.Add(CoordinatorScope.ForUnit(data.AuthorId, data.Edition.Id, data.Unit.Id));
        for (var i = 0; i < OfferUsage.MaxOffers + 3; i++)
        {
            Add(db, data, $"Oferta {i:00}", submit: true);
        }

        await db.SaveChangesAsync();

        var unit = await UsageAsync(new UsageTarget(DictionaryKind.Unit, data.Unit.Id), Everything);
        var field = await UsageAsync(new UsageTarget(DictionaryKind.ScienceField, data.Field.Id), Everything);

        Assert.Equal((OfferUsage.MaxOffers, 3, 0, 1), (unit.Offers.Count, unit.MoreOffers, unit.HiddenOffers, unit.Scopes));
        Assert.Equal(unit.Offers.Select(o => o.Title).Order(StringComparer.Ordinal), unit.Offers.Select(o => o.Title));
        Assert.Equal(0, field.Scopes);
    }
}
