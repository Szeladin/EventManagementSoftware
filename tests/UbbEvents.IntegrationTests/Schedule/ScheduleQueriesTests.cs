using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Common;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Schedule;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Locations;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Schedule;

[Collection(DatabaseCollection.Name)]
public sealed class ScheduleQueriesTests(DatabaseFixture fixture)
{
    private IScheduleQueries Queries => fixture.Services.GetRequiredService<IScheduleQueries>();

    private IScheduleExportQueries Export => fixture.Services.GetRequiredService<IScheduleExportQueries>();

    private IOfferReviewQueries Review => fixture.Services.GetRequiredService<IOfferReviewQueries>();

    private IUnitOfWorkFactory Units => fixture.Services.GetRequiredService<IUnitOfWorkFactory>();

    private Task<AppDbContext> DbAsync() => fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    private static MainEventAccess Planner(params CoordinatorScope[] scopes) => MainEventAccess.From(
        [RoleAccess.Create("Planista testowy", false, isScoped: true, [Permissions.PlanSchedule])],
        Permissions.PlanSchedule, false, scopes);

    [LocalDbFact]
    public async Task ListShowsOnlyOffersFromScopeAndCountsActiveSlots()
    {
        await using var db = await DbAsync();
        var (_, mine) = await TestData.EditionAsync(db);
        var (_, other) = await TestData.EditionAsync(db);
        var offer = await TestData.AcceptedOfferAsync(db, mine);
        var outside = await TestData.AcceptedOfferAsync(db, other);
        var active = await TestData.SlotAsync(db, offer, mine, 10);
        var cancelled = await TestData.SlotAsync(db, offer, mine, 10);
        cancelled.Cancel(null);
        await db.SaveChangesAsync();

        var page = await Queries.ListAsync(Planner(CoordinatorScope.ForMainEvent("p-1", mine.Id)), new ScheduleListFilter(), 0, 100);

        var item = Assert.Single(page.Items);
        Assert.Equal((offer.Id, 2, 1), (item.Id, item.RequiredSlots, item.PlannedSlots));
        Assert.DoesNotContain(page.Items, i => i.Id == outside.Id);
        Assert.NotEqual(0, active.Id);
    }

    [LocalDbFact]
    public async Task PlanHasSlotsLocationsAndSkipsOffersThatCannotBePlanned()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var offer = await TestData.AcceptedOfferAsync(db, mainEvent);
        var slot = await TestData.SlotAsync(db, offer, mainEvent, 10);

        var plan = await Queries.GetAsync(offer.Id);

        Assert.NotNull(plan);
        Assert.True(plan.CanFinish);
        Assert.Equal(mainEvent.Id, plan.MainEvent.Id);
        Assert.Equal(["Anna Nowak"], plan.Leaders);
        var item = Assert.Single(plan.Slots);
        Assert.Equal((slot.Id, SlotItem.VersionOf(slot)), (item.Id, item.Version));
        Assert.Contains(plan.Locations, l => l.Id == slot.LocationId);
        Assert.Null(await Queries.GetAsync(int.MaxValue));
    }

    [LocalDbFact]
    public async Task ExportHasEveryTermSortedByDayBuildingRoomAndTime()
    {
        await using var db = await DbAsync();
        var (edition, mainEvent) = await TestData.EditionAsync(db);
        var (_, otherEvent) = await TestData.EditionAsync(db);
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var first = Building.Create("A " + suffix, null);
        var second = Building.Create("B " + suffix, null);
        db.Buildings.AddRange(first, second);
        await db.SaveChangesAsync();
        var roomB = Location.CreatePermanent(second.Id, "Sala 1", 30);
        var roomA2 = Location.CreatePermanent(first.Id, "Sala 2", 30);
        var roomA1 = Location.CreatePermanent(first.Id, "Sala 1", 30);
        var tent = Location.CreateTemporary(edition.Id, "Namiot", 30);
        db.Locations.AddRange(roomB, roomA2, roomA1, tent);
        await db.SaveChangesAsync();
        var offer = await TestData.AcceptedOfferAsync(db, mainEvent);
        var outside = await TestData.AcceptedOfferAsync(db, otherEvent);
        Slot Add(Offer target, MainEvent owner, DateOnly day, int hour, Location room, ReservationKinds kinds = ReservationKinds.All)
        {
            var slot = Slot.Plan(target, owner, new SlotTerm(day, new TimeOnly(hour, 0), null, room.Id, 10, kinds));
            db.Slots.Add(slot);
            return slot;
        }

        var nextDay = Add(offer, mainEvent, TestData.FirstDay.AddDays(1), 8, roomA1);
        var inTent = Add(offer, mainEvent, TestData.FirstDay, 8, tent, ReservationKinds.None);
        var inB = Add(offer, mainEvent, TestData.FirstDay, 8, roomB);
        var inA2 = Add(offer, mainEvent, TestData.FirstDay, 9, roomA2);
        var late = Add(offer, mainEvent, TestData.FirstDay, 12, roomA1);
        var early = Add(offer, mainEvent, TestData.FirstDay, 10, roomA1);
        var foreign = Add(outside, otherEvent, TestData.FirstDay, 8, roomA1);
        inA2.Cancel(null);
        await db.SaveChangesAsync();
        PathDetails Details(string name) => new(name, null, null, null, TestData.FirstDay, "Hol", null, PathMode.Limited, 10, ReservationKinds.All);
        var path = EducationPath.Create(mainEvent, Details("Ścieżka Z"), [PathTerm.From(early, mainEvent.Id)]);
        var cancelledPath = EducationPath.Create(mainEvent, Details("Ścieżka A"), [PathTerm.From(early, mainEvent.Id)]);
        cancelledPath.Cancel(null);
        db.Paths.AddRange(path, cancelledPath);
        await db.SaveChangesAsync();

        var rows = await Export.ExportAsync(Planner(CoordinatorScope.ForMainEvent("p-1", mainEvent.Id)), mainEvent.Id);
        var everything = await Export.ExportAsync(Planner(CoordinatorScope.ForMainEvent("p-1", mainEvent.Id)), null);
        var outsideScope = await Export.ExportAsync(Planner(CoordinatorScope.ForMainEvent("p-1", mainEvent.Id)), otherEvent.Id);
        var chief = MainEventAccess.From(
            [RoleAccess.Create("Planista główny", false, isScoped: false, [Permissions.PlanSchedule])], Permissions.PlanSchedule, false, []);
        var otherOnly = await Export.ExportAsync(chief, otherEvent.Id);

        Assert.Equal([early.Id, late.Id, inA2.Id, inB.Id, inTent.Id, nextDay.Id], rows.Select(r => r.SlotId));
        var withPath = rows[0];
        Assert.Equal(("A " + suffix, "Sala 1", offer.Title), (withPath.BuildingName, withPath.LocationName, withPath.Title));
        Assert.Equal(["Ścieżka Z"], withPath.Paths.Select(p => p.NamePl));
        Assert.Equal(SlotStatus.Cancelled, rows[2].Status);
        Assert.Equal((null, ReservationKinds.None), (rows[4].BuildingName, rows[4].AllowedKinds));
        Assert.DoesNotContain(everything, r => r.SlotId == foreign.Id);
        Assert.Empty(outsideScope);
        Assert.Equal([foreign.Id], otherOnly.Select(r => r.SlotId));
    }

    [LocalDbFact]
    public async Task GridHasActiveTermsOfTheDayWithRoomData()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var offer = await TestData.AcceptedOfferAsync(db, mainEvent);
        var active = await TestData.SlotAsync(db, offer, mainEvent, 10);
        var cancelled = await TestData.SlotAsync(db, offer, mainEvent, 10);
        cancelled.Cancel(null);
        await db.SaveChangesAsync();

        var today = await Queries.GridAsync(TestData.FirstDay);
        var otherDay = await Queries.GridAsync(TestData.FirstDay.AddDays(1));

        var row = Assert.Single(today, r => r.OfferId == offer.Id);
        Assert.Equal((active.Id, mainEvent.Id, "Drukowanie 3D"), (row.SlotId, row.MainEventId, row.Title));
        Assert.NotNull(row.BuildingName);
        Assert.DoesNotContain(otherDay, r => r.OfferId == offer.Id);
    }

    [LocalDbFact]
    public async Task RecommenderSeesOwnUnitOnlyInOwnEdition()
    {
        await using var db = await DbAsync();
        var (edition, mainEvent) = await TestData.EditionAsync(db);
        var (_, otherEvent) = await TestData.EditionAsync(db);
        var author = await TestData.AdminIdAsync(db);
        var type = await db.ActivityTypes.SingleAsync(t => t.NamePl == "Warsztat");
        var field = await db.ScienceFields.OrderBy(x => x.Id).FirstAsync();
        var group = await db.TargetGroups.OrderBy(x => x.Id).FirstAsync();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var unit = (Unit)DictionaryEntry.Create(DictionaryKind.Unit, "Wydział A " + suffix, null, 10);
        var otherUnit = (Unit)DictionaryEntry.Create(DictionaryKind.Unit, "Wydział B " + suffix, null, 20);
        db.Units.AddRange(unit, otherUnit);
        await db.SaveChangesAsync();
        Offer Create(MainEvent target, Unit owner)
        {
            var content = new OfferContent(target.Id, type.Id, owner.Id, field.Id, group.Id, "Jednostka", "Opis.", 90, 1, 20, null, null);
            var offer = Offer.Create(author, content, type, [new OfferLeaderData(null, "Jan", "Kowal", "jan@example.com")], [], TestData.Now);
            offer.Submit(type, author, TestData.Now);
            db.Offers.Add(offer);
            return offer;
        }

        var own = Create(mainEvent, unit);
        var wrongUnit = Create(mainEvent, otherUnit);
        var wrongEdition = Create(otherEvent, unit);
        await db.SaveChangesAsync();
        var access = OfferReviewAccess.From(
            [RoleAccess.Create("Opiniujący testowy", false, isScoped: true, [Permissions.RecommendOffers])], false,
            [CoordinatorScope.ForUnit("r-1", edition.Id, unit.Id)]);

        var page = await Review.ListAsync(
            access, "r-1", new OfferReviewFilter(Worklist: OfferWorklist.ToRecommend, AllEditions: true), 0, 100, new DateOnly(2030, 3, 1));

        Assert.Equal(own.Id, Assert.Single(page.Items).Id);
        Assert.DoesNotContain(page.Items, i => i.Id == wrongUnit.Id || i.Id == wrongEdition.Id);
    }

    [LocalDbFact]
    public async Task SerializableUnitRollsBackWhenActionFails()
    {
        var name = "Budynek " + Guid.NewGuid().ToString("N")[..10];

        var result = await Units.SerializableAsync(async work =>
        {
            work.Buildings.Add(Building.Create(name, null));
            await work.SaveAsync();
            return Result.Fail(AppErrors.NotFound);
        });

        await using var db = await DbAsync();
        Assert.Equal(AppErrors.NotFound, result.Error);
        Assert.False(await db.Buildings.AnyAsync(b => b.Name == name));
    }

    [LocalDbFact]
    public async Task SerializableUnitCommitsAfterSuccess()
    {
        var name = "Budynek " + Guid.NewGuid().ToString("N")[..10];

        var result = await Units.SerializableAsync(async work =>
        {
            work.Buildings.Add(Building.Create(name, null));
            return await work.SaveAsync();
        });

        await using var db = await DbAsync();
        Assert.True(result.Succeeded);
        Assert.True(await db.Buildings.AnyAsync(b => b.Name == name));
    }

    [LocalDbFact]
    public async Task DeadlockBecomesConcurrencyError()
    {
        int id;
        await using (var db = await DbAsync())
        {
            var building = Building.Create("Budynek " + Guid.NewGuid().ToString("N")[..10], null);
            db.Buildings.Add(building);
            await db.SaveChangesAsync();
            id = building.Id;
        }

        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<Result> Change(TaskCompletionSource mine, TaskCompletionSource other) => Task.Run(() => Units.SerializableAsync(async work =>
        {
            var building = await work.Buildings.FindAsync(id);
            mine.SetResult();
            await other.Task;
            building!.Update("Budynek " + Guid.NewGuid().ToString("N")[..10], null);
            return await work.SaveAsync();
        }));

        var results = await Task.WhenAll(Change(first, second), Change(second, first));

        Assert.Single(results, r => r.Succeeded);
        Assert.Single(results, r => r.Error == AppErrors.Concurrency);
    }
}