using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Paths;
using UbbEvents.Application.Reservations;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Paths;

[Collection(DatabaseCollection.Name)]
public sealed class PathReservationFlowTests(DatabaseFixture fixture)
{
    private async Task<AppDbContext> DbAsync() =>
        await fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    private async Task<T> AsAsync<T>(string userId, Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin(userId);
        return await action(scope.ServiceProvider);
    }

    private async Task<(int PathId, int Small, int Large)> PathAsync(PathMode mode, int? capacity, int smallCapacity = 3)
    {
        await using var db = await DbAsync();
        var (edition, mainEvent) = await TestData.EditionAsync(db);
        edition.SetTimeWindow(TimeWindowKind.Registration, TestClock.Today.AddDays(-1), TestData.FirstDay.AddDays(-1));
        edition.Publish();
        var first = await TestData.AcceptedOfferAsync(db, mainEvent);
        var second = await TestData.AcceptedOfferAsync(db, mainEvent);
        var small = await TestData.SlotAsync(db, first, mainEvent, capacity: smallCapacity);
        var location = await db.Locations.OrderBy(x => x.Id).FirstAsync();
        var large = Slot.Plan(second, mainEvent, new SlotTerm(TestData.FirstDay, new TimeOnly(12, 0), null, location.Id, 20));
        db.Slots.Add(large);
        first.FinishPlanning(1, "coordinator-1", TestData.Now);
        second.FinishPlanning(1, "coordinator-1", TestData.Now);
        await db.SaveChangesAsync();

        var details = new PathDetails("Ścieżka testowa", null, null, null, TestData.FirstDay, "Hol", null, mode, capacity, ReservationKinds.All);
        var path = EducationPath.Create(mainEvent, details, [PathTerm.From(small, mainEvent.Id), PathTerm.From(large, mainEvent.Id)]);
        path.Publish();
        db.Paths.Add(path);
        await db.SaveChangesAsync();
        return (path.Id, small.Id, large.Id);
    }

    private Task<Result<int>> ReserveAsync(string userId, int pathId, int places) =>
        AsAsync(userId, s => s.GetRequiredService<ReservePath>().ExecuteAsync(
            new ReservePathInput(pathId, new ReservationDetails(ReservationKind.Private, places), ClauseAccepted: true)));

    private async Task<(int Path, int Small, int Large)> CountersAsync(int pathId, int small, int large)
    {
        await using var db = await DbAsync();
        var path = await db.Paths.AsNoTracking().Where(p => p.Id == pathId).Select(p => p.ReservedPlaces).SingleAsync();
        var slots = await db.Slots.AsNoTracking().Where(s => s.Id == small || s.Id == large).ToDictionaryAsync(s => s.Id, s => s.ReservedPlaces);
        return (path, slots[small], slots[large]);
    }

    private async Task<string[]> UsersAsync(int count)
    {
        var users = new string[count];
        for (var i = 0; i < count; i++)
        {
            users[i] = (await TestUsers.CreateAsync(fixture.Services, "Osoba", $"Równoczesna {i}", confirmed: true)).Id;
        }

        return users;
    }

    [LocalDbFact]
    public async Task ReservedKindOfThePathCannotBeTurnedOff()
    {
        var (pathId, small, large) = await PathAsync(PathMode.Limited, 10);
        Assert.True((await ReserveAsync((await UsersAsync(1))[0], pathId, 2)).Succeeded);

        async Task<Result<int>> SaveKindsAsync(ReservationKinds kinds)
        {
            await using var db = await DbAsync();
            var path = await db.Paths.AsNoTracking().Include(p => p.Slots).SingleAsync(p => p.Id == pathId);
            var details = new PathDetails("Ścieżka testowa", null, null, null, path.Date, "Hol", null, PathMode.Limited, 10, kinds);
            return await AsAsync("planujacy", s => s.GetRequiredService<SavePath>().ExecuteAsync(
                new SavePathInput(pathId, path.MainEventId, details, [small, large], PathVersion.Of(path))));
        }

        Assert.Equal(DomainErrors.KindHasReservations, (await SaveKindsAsync(ReservationKinds.Group)).Error);
        Assert.Equal(DomainErrors.KindHasReservations, (await SaveKindsAsync(ReservationKinds.None)).Error);
        Assert.True((await SaveKindsAsync(ReservationKinds.Private)).Succeeded);
    }

    [LocalDbFact]
    public async Task ConcurrentBookingsDoNotOverbookThePathOrItsTerms()
    {
        var (pathId, small, large) = await PathAsync(PathMode.Limited, 10);
        var users = await UsersAsync(12);

        var results = await Task.WhenAll(users.Select(u => Task.Run(() => ReserveAsync(u, pathId, 1))));

        var booked = results.Count(r => r.Succeeded);
        Assert.InRange(booked, 1, 3);
        Assert.All(results.Where(r => !r.Succeeded), r => Assert.Contains(r.Error, new[] { AppErrors.NoPlaces, AppErrors.Concurrency }));
        Assert.Equal((booked, booked, booked), await CountersAsync(pathId, small, large));
    }

    [LocalDbFact]
    public async Task ExclusivePathTakesOneBookingEvenAtOnce()
    {
        var (pathId, small, large) = await PathAsync(PathMode.Exclusive, null, smallCapacity: 20);
        var users = await UsersAsync(6);

        var results = await Task.WhenAll(users.Select(u => Task.Run(() => ReserveAsync(u, pathId, 2))));

        Assert.Equal(1, results.Count(r => r.Succeeded));
        Assert.Equal((2, 2, 2), await CountersAsync(pathId, small, large));
    }

    [LocalDbFact]
    public async Task SimultaneousPrivateBookingsOfOneAccountGiveOneReservation()
    {
        var (pathId, small, large) = await PathAsync(PathMode.Limited, 10, smallCapacity: 20);
        var (otherPathId, _, _) = await PathAsync(PathMode.Limited, 10, smallCapacity: 20);
        var users = await UsersAsync(2);

        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(() => ReserveAsync(users[0], pathId, 1))));

        Assert.Single(results, r => r.Succeeded);
        Assert.All(results.Where(r => !r.Succeeded), r => Assert.Contains(r.Error, new[] { AppErrors.PrivateReservationExists, AppErrors.Concurrency }));
        Assert.Equal(AppErrors.PrivateReservationExists, (await ReserveAsync(users[0], pathId, 1)).Error);
        Assert.Equal((1, 1, 1), await CountersAsync(pathId, small, large));
        Assert.True((await ReserveAsync(users[0], otherPathId, 1)).Succeeded);
        Assert.True((await ReserveAsync(users[1], pathId, 1)).Succeeded);
    }

    [LocalDbFact]
    public async Task LimitedPathStopsAtItsOwnLimit()
    {
        var (pathId, small, large) = await PathAsync(PathMode.Limited, 2, smallCapacity: 20);
        var users = await UsersAsync(2);

        Assert.True((await ReserveAsync(users[0], pathId, 2)).Succeeded);
        Assert.Equal(AppErrors.NoPlaces, (await ReserveAsync(users[1], pathId, 1)).Error);
        Assert.Equal((2, 2, 2), await CountersAsync(pathId, small, large));
    }

    [LocalDbFact]
    public async Task MyReservationsShowThePathWithItsPlan()
    {
        var (pathId, _, _) = await PathAsync(PathMode.Limited, 10);
        var users = await UsersAsync(1);
        Assert.True((await ReserveAsync(users[0], pathId, 2)).Succeeded);
        Task<IReadOnlyList<MyReservationRow>> MineAsync() =>
            AsAsync(users[0], s => s.GetRequiredService<IReservationQueries>().MineAsync(users[0]));

        var row = Assert.Single(await MineAsync());

        Assert.Equal((pathId, (int?)null, "Ścieżka testowa", "Hol", 2), (row.PathId, row.SlotId, row.Title, row.Place, row.Participants));
        Assert.Equal([new TimeOnly(10, 0), new TimeOnly(12, 0)], row.Plan!.Select(s => s.StartTime));
        Assert.Equal((new TimeOnly(10, 0), row.Plan![1].EndTime, false), (row.StartTime, row.EndTime, row.SlotCancelled));

        Assert.True((await AsAsync("admin", s => s.GetRequiredService<CancelPath>().ExecuteAsync(pathId, "Odwołana."))).Succeeded);
        row = Assert.Single(await MineAsync());
        Assert.Equal((ReservationStatus.CancelledByOrganizer, true), (row.Status, row.SlotCancelled));
    }

    [LocalDbFact]
    public async Task PanelShowsThePathAndOrganizerCancellationReturnsPlaces()
    {
        var (pathId, small, large) = await PathAsync(PathMode.Limited, 10);
        var users = await UsersAsync(1);
        var booked = await ReserveAsync(users[0], pathId, 2);
        Assert.True(booked.Succeeded);
        Task<T> QueryAsync<T>(Func<IReservationQueries, Task<T>> query) =>
            AsAsync("admin", s => query(s.GetRequiredService<IReservationQueries>()));

        var panel = (await QueryAsync(q => q.PathAsync(pathId)))!;
        var row = Assert.Single(await QueryAsync(q => q.PathsAsync(panel.MainEventId)), p => p.PathId == pathId);
        var share = Assert.Single((await QueryAsync(q => q.TermAsync(small)))!.Paths);

        Assert.Equal((2, 1, new TimeOnly(10, 0)), (row.ReservedPlaces, row.ActiveReservations, row.StartTime));
        Assert.Equal((2, "Hol", booked.Value), (panel.Plan.Count, panel.MeetingPoint, Assert.Single(panel.Reservations).Id));
        Assert.Equal((pathId, 2), (share.PathId, share.ReservedPlaces));

        var cancelled = await AsAsync("admin", s => s.GetRequiredService<CancelReservationByOrganizer>()
            .ExecuteAsync(new OrganizerCancelInput(booked.Value, "Brak autokaru.")));
        Assert.True(cancelled.Succeeded);
        Assert.Equal((0, 0, 0), await CountersAsync(pathId, small, large));
        Assert.Equal(0, Assert.Single(await QueryAsync(q => q.PathsAsync(panel.MainEventId)), p => p.PathId == pathId).ActiveReservations);
    }

    [LocalDbFact]
    public async Task CancelledPathAndDeletedAccountReturnPlaces()
    {
        var (pathId, small, large) = await PathAsync(PathMode.Limited, 10);
        var users = await UsersAsync(2);
        var first = await ReserveAsync(users[0], pathId, 1);
        var second = await ReserveAsync(users[1], pathId, 2);
        Assert.True(first.Succeeded && second.Succeeded);

        await AsAsync(users[0], async s =>
        {
            await s.GetRequiredService<IAccountIdentity>().DeleteAsync(users[0]);
            return true;
        });
        Assert.Equal((2, 2, 2), await CountersAsync(pathId, small, large));

        var cancelled = await AsAsync("admin", s => s.GetRequiredService<CancelPath>().ExecuteAsync(pathId, "Za mało chętnych."));
        Assert.True(cancelled.Succeeded);
        Assert.Equal((0, 0, 0), await CountersAsync(pathId, small, large));

        await using var db = await DbAsync();
        var stored = await db.Reservations.AsNoTracking().Where(r => r.PathId == pathId).ToDictionaryAsync(r => r.Id);
        Assert.Equal(ReservationStatus.CancelledByUser, stored[first.Value].Status);
        Assert.Equal((ReservationStatus.CancelledByOrganizer, "Za mało chętnych."), (stored[second.Value].Status, stored[second.Value].CancellationNote));
        Assert.Equal(PathStatus.Cancelled, (await db.Paths.AsNoTracking().SingleAsync(p => p.Id == pathId)).Status);
    }
}