using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Common;
using UbbEvents.Application.Paths;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Paths;

[Collection(DatabaseCollection.Name)]
public sealed class PathFlowTests(DatabaseFixture fixture)
{
    private async Task<AppDbContext> DbAsync() =>
        await fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    private async Task<T> AsAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        return await action(scope.ServiceProvider);
    }

    private static PathDetails Details(string name) =>
        new(name, null, null, null, TestData.FirstDay, "Hol", new TimeOnly(9, 45), PathMode.Exclusive, null, ReservationKinds.Group);

    private async Task<(int MainEventId, int Morning, int Noon)> DayAsync()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var first = await TestData.AcceptedOfferAsync(db, mainEvent);
        var second = await TestData.AcceptedOfferAsync(db, mainEvent);
        var morning = await TestData.SlotAsync(db, first, mainEvent, capacity: 20);
        var location = await db.Locations.OrderBy(x => x.Id).FirstAsync();
        var noon = Slot.Plan(second, mainEvent, new SlotTerm(TestData.FirstDay, new TimeOnly(12, 0), null, location.Id, 20));
        db.Slots.Add(noon);
        db.Slots.Add(Slot.Plan(second, mainEvent, new SlotTerm(TestData.FirstDay.AddDays(1), new TimeOnly(10, 0), null, location.Id, 20)));
        var unplanned = await TestData.AcceptedOfferAsync(db, mainEvent);
        db.Slots.Add(Slot.Plan(unplanned, mainEvent, new SlotTerm(TestData.FirstDay, new TimeOnly(14, 0), null, location.Id, 20)));
        first.FinishPlanning(1, "coordinator-1", TestData.Now);
        second.FinishPlanning(1, "coordinator-1", TestData.Now);
        await db.SaveChangesAsync();
        return (mainEvent.Id, morning.Id, noon.Id);
    }

    private Task<Result<int>> SaveAsync(int mainEventId, int[] slots, string name, int? pathId = null, string? version = null) =>
        AsAsync(s => s.GetRequiredService<SavePath>().ExecuteAsync(new SavePathInput(pathId, mainEventId, Details(name), slots, version)));

    [LocalDbFact]
    public async Task PathIsComposedEditedAndListed()
    {
        var (mainEventId, morning, noon) = await DayAsync();

        var day = await AsAsync(s => s.GetRequiredService<GetPathDayTerms>().ExecuteAsync(mainEventId, TestData.FirstDay));
        Assert.Equal([morning, noon], day.Select(t => t.SlotId));

        var saved = await SaveAsync(mainEventId, [noon, morning], "Ścieżka A");
        Assert.True(saved.Succeeded);
        var editor = (await AsAsync(s => s.GetRequiredService<GetPath>().ExecuteAsync(saved.Value)))!;
        Assert.Equal([morning, noon], editor.Terms.Select(t => t.SlotId));
        Assert.Equal(("Ścieżka A", "Hol", PathMode.Exclusive), (editor.Details.NamePl, editor.Details.MeetingPoint, editor.Details.Mode));
        Assert.False(string.IsNullOrEmpty(editor.Version));

        var lunch = new PathPointInput(new TimeOnly(11, 30), new TimeOnly(12, 0), "Obiad", null, "Stołówka");
        Assert.True((await AsAsync(s => s.GetRequiredService<SavePathPoint>().ExecuteAsync(new SavePathPointInput(saved.Value, null, lunch)))).Succeeded);
        var other = await SaveAsync(mainEventId, [morning], "Ścieżka B");
        Assert.Equal(1, (await AsAsync(s => s.GetRequiredService<CopyPathPoints>().ExecuteAsync(other.Value, saved.Value))).Value);

        var list = await AsAsync(s => s.GetRequiredService<ListPaths>().ExecuteAsync(mainEventId));
        Assert.Equal(mainEventId, list.MainEventId);
        Assert.Equal([("Ścieżka A", 2, 1), ("Ścieżka B", 1, 1)], list.Paths.Select(p => (p.NamePl, p.Terms, p.Points)));
    }

    [LocalDbFact]
    public async Task StaleVersionIsRejectedByTheDatabase()
    {
        var (mainEventId, morning, noon) = await DayAsync();
        var saved = await SaveAsync(mainEventId, [morning], "Ścieżka C");
        var version = (await AsAsync(s => s.GetRequiredService<GetPath>().ExecuteAsync(saved.Value)))!.Version;

        Assert.True((await SaveAsync(mainEventId, [morning, noon], "Ścieżka C", saved.Value, version)).Succeeded);
        Assert.Equal(AppErrors.Concurrency, (await SaveAsync(mainEventId, [morning], "Ścieżka C", saved.Value, version)).Error);

        await using var db = await DbAsync();
        Assert.Equal(2, await db.Set<PathSlot>().CountAsync(s => s.PathId == saved.Value));
    }

    [LocalDbFact]
    public async Task BookingDoesNotInvalidateTheOpenEditor()
    {
        var (mainEventId, morning, _) = await DayAsync();
        var saved = await SaveAsync(mainEventId, [morning], "Ścieżka F");
        await using (var db = await DbAsync())
        {
            (await db.Paths.Include(p => p.Slots).SingleAsync(p => p.Id == saved.Value)).Publish();
            await db.SaveChangesAsync();
        }

        var version = (await AsAsync(s => s.GetRequiredService<GetPath>().ExecuteAsync(saved.Value)))!.Version;
        await using (var db = await DbAsync())
        {
            await db.Paths.Where(p => p.Id == saved.Value).ExecuteUpdateAsync(s => s.SetProperty(p => p.ReservedPlaces, 1));
        }

        Assert.True((await SaveAsync(mainEventId, [morning], "Ścieżka F2", saved.Value, version)).Succeeded);
        await using var check = await DbAsync();
        var path = await check.Paths.SingleAsync(p => p.Id == saved.Value);
        Assert.Equal(("Ścieżka F2", 1), (path.NamePl, path.ReservedPlaces));
    }

    [LocalDbFact]
    public async Task SimultaneousEditsOfOnePathLeaveOneOfThem()
    {
        var (mainEventId, morning, noon) = await DayAsync();
        var saved = await SaveAsync(mainEventId, [morning], "Ścieżka G");
        var version = (await AsAsync(s => s.GetRequiredService<GetPath>().ExecuteAsync(saved.Value)))!.Version;

        var results = await Task.WhenAll(
            Task.Run(() => SaveAsync(mainEventId, [morning, noon], "Ścieżka G", saved.Value, version)),
            Task.Run(() => SaveAsync(mainEventId, [noon], "Ścieżka G", saved.Value, version)));

        Assert.Single(results, r => r.Succeeded);
        Assert.Equal(AppErrors.Concurrency, Assert.Single(results, r => !r.Succeeded).Error);
    }

    [LocalDbFact]
    public async Task PathThatHadReservationsStays()
    {
        var (mainEventId, morning, _) = await DayAsync();
        var kept = await SaveAsync(mainEventId, [morning], "Ścieżka D");
        var removed = await SaveAsync(mainEventId, [morning], "Ścieżka E");
        var user = await TestUsers.CreateAsync(fixture.Services, "Ola", "Grupowa", confirmed: true);
        await using (var db = await DbAsync())
        {
            var path = await db.Paths.Include(p => p.Slots).SingleAsync(p => p.Id == kept.Value);
            path.Publish();
            var reservation = Reservation.Create(
                user.Id, path, new ReservationDetails(ReservationKind.Group, 10, 1, "SP 5"), TestData.Now);
            reservation.Cancel(byOrganizer: false, null, TestData.Now);
            db.Reservations.Add(reservation);
            await db.SaveChangesAsync();
        }

        Assert.False((await AsAsync(s => s.GetRequiredService<GetPath>().ExecuteAsync(kept.Value)))!.CanRemove);
        Assert.True((await AsAsync(s => s.GetRequiredService<GetPath>().ExecuteAsync(removed.Value)))!.CanRemove);
        var remove = await AsAsync(s => s.GetRequiredService<RemovePath>().ExecuteAsync(kept.Value));
        Assert.Equal(DomainErrors.PathHasReservations, remove.Error);
        Assert.True((await AsAsync(s => s.GetRequiredService<RemovePath>().ExecuteAsync(removed.Value))).Succeeded);

        await using var check = await DbAsync();
        Assert.True(await check.Paths.AnyAsync(p => p.Id == kept.Value));
        Assert.False(await check.Paths.AnyAsync(p => p.Id == removed.Value));
    }
}