using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Schedule;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Locations;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.Infrastructure.Schedule;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Schedule;

[Collection(DatabaseCollection.Name)]
public sealed class OfferCompletionTests(DatabaseFixture fixture)
{
    private static readonly DateOnly Today = TestClock.Today;
    private static readonly TimeOnly Ten = new(10, 0);

    private Task<AppDbContext> DbAsync() => fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    private async Task<int> CompleteAsync()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var system = TestActors.AsSystem();
        return await scope.ServiceProvider.GetRequiredService<CompleteFinishedOffers>().ExecuteAsync();
    }

    private static async Task<MainEvent> EventAsync(AppDbContext db, DateOnly first, DateOnly last)
    {
        var edition = Edition.Create("Edycja " + Guid.NewGuid().ToString("N")[..8], null, null, null, first, last);
        var mainEvent = edition.AddMainEvent("Piknik", null, null, null, first, last);
        db.Editions.Add(edition);
        await db.SaveChangesAsync();
        return mainEvent;
    }

    private static async Task<int> RoomAsync(AppDbContext db)
    {
        var building = await db.Buildings.OrderBy(x => x.Id).FirstAsync();
        var room = Location.CreatePermanent(building.Id, "Sala " + Guid.NewGuid().ToString("N")[..10], null);
        db.Locations.Add(room);
        await db.SaveChangesAsync();
        return room.Id;
    }

    private static async Task<Offer> OfferAsync(AppDbContext db, MainEvent mainEvent, int room, bool schedule, params DateOnly[] days)
    {
        var author = await TestData.AdminIdAsync(db);
        var type = await db.ActivityTypes.SingleAsync(t => t.NamePl == "Warsztat");
        var content = new OfferContent(
            mainEvent.Id, type.Id, null, (await db.ScienceFields.OrderBy(x => x.Id).FirstAsync()).Id, (await db.TargetGroups.OrderBy(x => x.Id).FirstAsync()).Id,
            "Druk 3D", "Opis.", 60, days.Length + 1, 20, null, null);
        var offer = Offer.Create(
            author, content, type, [new OfferLeaderData(null, "Jan", "Kowal", $"{Guid.NewGuid():N}@example.com")], [], TestData.Now);
        offer.Submit(type, author, TestData.Now);
        offer.Decide(OfferDecision.Accept, null, "coordinator-1", TestData.Now);
        db.Offers.Add(offer);
        await db.SaveChangesAsync();
        foreach (var day in days)
        {
            db.Slots.Add(Slot.Plan(offer, mainEvent, new SlotTerm(day, Ten, null, room, null)));
        }

        if (schedule)
        {
            offer.FinishPlanning(days.Length, "coordinator-1", TestData.Now);
        }

        await db.SaveChangesAsync();
        return offer;
    }

    private static async Task<OfferStatus> StatusAsync(AppDbContext db, int id) =>
        (await db.Offers.AsNoTracking().SingleAsync(o => o.Id == id)).Status;

    [LocalDbFact]
    public async Task OfferWhoseTermsAllPassedIsCompletedEvenWithCancelledOne()
    {
        await using var db = await DbAsync();
        var mainEvent = await EventAsync(db, Today.AddDays(-5), Today.AddDays(-1));
        var offer = await OfferAsync(db, mainEvent, await RoomAsync(db), true, Today.AddDays(-3), Today.AddDays(-2));
        (await db.Slots.OrderBy(s => s.Id).FirstAsync(s => s.OfferId == offer.Id)).Cancel(null);
        await db.SaveChangesAsync();

        await CompleteAsync();

        var saved = await db.Offers.AsNoTracking().Include(o => o.History).SingleAsync(o => o.Id == offer.Id);
        Assert.Equal(OfferStatus.Completed, saved.Status);
        Assert.Contains(saved.History, h => h.Action == OfferHistoryAction.Completed);
    }

    [LocalDbFact]
    public async Task OfferWithFutureTermStaysScheduled()
    {
        await using var db = await DbAsync();
        var mainEvent = await EventAsync(db, Today.AddDays(-2), Today.AddDays(2));
        var offer = await OfferAsync(db, mainEvent, await RoomAsync(db), true, Today.AddDays(-1), Today.AddDays(1));

        await CompleteAsync();

        Assert.Equal(OfferStatus.Scheduled, await StatusAsync(db, offer.Id));
    }

    [LocalDbFact]
    public async Task AcceptedOfferWithPastTermsIsNotCompleted()
    {
        await using var db = await DbAsync();
        var mainEvent = await EventAsync(db, Today.AddDays(-5), Today.AddDays(-1));
        var offer = await OfferAsync(db, mainEvent, await RoomAsync(db), false, Today.AddDays(-3));

        await CompleteAsync();

        Assert.Equal(OfferStatus.Accepted, await StatusAsync(db, offer.Id));
    }

    [LocalDbFact]
    public async Task PendingChangeIsWithdrawnWithCompletion()
    {
        await using var db = await DbAsync();
        var mainEvent = await EventAsync(db, Today.AddDays(-5), Today.AddDays(-1));
        var offer = await OfferAsync(db, mainEvent, await RoomAsync(db), true, Today.AddDays(-3));
        var leaders = await db.Set<OfferLeader>().AsNoTracking().Where(l => l.OfferId == offer.Id)
            .Select(l => new OfferLeaderData(l.Id, l.FirstName, l.LastName, l.Email)).ToListAsync();
        var request = OfferChangeRequest.Create(
            offer.Id, offer.AuthorId!, new OfferChange("Nowy tytuł", 60, 2, 20, null, null, leaders, []), TestData.Now);
        db.OfferChangeRequests.Add(request);
        await db.SaveChangesAsync();

        await CompleteAsync();

        Assert.Equal(OfferChangeStatus.Withdrawn, (await db.OfferChangeRequests.AsNoTracking().SingleAsync(r => r.Id == request.Id)).Status);
    }

    [LocalDbFact]
    public async Task TermCountsAsPassedFromItsEndTime()
    {
        await using var db = await DbAsync();
        var mainEvent = await EventAsync(db, TestData.FirstDay, TestData.LastDay);
        var offer = await OfferAsync(db, mainEvent, await RoomAsync(db), true, TestData.FirstDay);
        var units = fixture.Services.GetRequiredService<IUnitOfWorkFactory>();
        await using var work = await units.BeginAsync();

        var before = await work.Offers.FinishedAsync(TestData.FirstDay, new TimeOnly(10, 59), 1000);
        var atEnd = await work.Offers.FinishedAsync(TestData.FirstDay, new TimeOnly(11, 0), 1000);

        Assert.DoesNotContain(before, o => o.Id == offer.Id);
        Assert.Contains(atEnd, o => o.Id == offer.Id);
    }

    [LocalDbFact]
    public async Task WorkerCompletesFinishedOffersWhenItStarts()
    {
        await using var db = await DbAsync();
        var mainEvent = await EventAsync(db, Today.AddDays(-5), Today.AddDays(-1));
        var offer = await OfferAsync(db, mainEvent, await RoomAsync(db), true, Today.AddDays(-3));
        using var worker = new OfferCompletionWorker(
            fixture.Services.GetRequiredService<IServiceScopeFactory>(), TestClock.Instance, NullLogger<OfferCompletionWorker>.Instance);

        await worker.StartAsync(default);
        for (var i = 0; i < 100 && await StatusAsync(db, offer.Id) != OfferStatus.Completed; i++)
        {
            await Task.Delay(100);
        }

        await worker.StopAsync(default);

        Assert.Equal(OfferStatus.Completed, await StatusAsync(db, offer.Id));
    }

    [LocalDbFact]
    public async Task PastTermCannotBeRestored()
    {
        await using var db = await DbAsync();
        var mainEvent = await EventAsync(db, Today.AddDays(-5), Today.AddDays(-1));
        var offer = await OfferAsync(db, mainEvent, await RoomAsync(db), false, Today.AddDays(-3));
        var slot = await db.Slots.SingleAsync(s => s.OfferId == offer.Id);
        slot.Cancel(null);
        await db.SaveChangesAsync();

        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        var result = await scope.ServiceProvider.GetRequiredService<RestorePlanSlot>().ExecuteAsync(offer.Id, slot.Id);

        Assert.Equal(DomainErrors.RestorePast, result.Error);
        Assert.True((await db.Slots.AsNoTracking().SingleAsync(s => s.Id == slot.Id)).IsCancelled);
    }
}