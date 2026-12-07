using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Reservations;

[Collection(DatabaseCollection.Name)]
public sealed class ReservationRepositoryTests(DatabaseFixture fixture)
{
    private static readonly ReservationDetails Two = new(ReservationKind.Private, 2);

    private IUnitOfWorkFactory Units => fixture.Services.GetRequiredService<IUnitOfWorkFactory>();

    private async Task<AppDbContext> DbAsync() =>
        await fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    private async Task<Slot> SlotAsync(int capacity)
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var offer = await TestData.AcceptedOfferAsync(db, mainEvent);
        return await TestData.SlotAsync(db, offer, mainEvent, capacity);
    }

    private async Task<int> ReservedAsync(int slotId)
    {
        await using var db = await DbAsync();
        return await db.Slots.AsNoTracking().Where(s => s.Id == slotId).Select(s => s.ReservedPlaces).SingleAsync();
    }

    private async Task<bool> TakeAsync(int slotId, int places)
    {
        await using var work = await Units.BeginAsync();
        return await work.Reservations.TryTakeSlotPlacesAsync(slotId, places);
    }

    [LocalDbFact]
    public async Task PlacesAreTakenOnlyWhileTheyFit()
    {
        var slot = await SlotAsync(capacity: 3);

        Assert.True(await TakeAsync(slot.Id, 2));
        Assert.False(await TakeAsync(slot.Id, 2));
        Assert.True(await TakeAsync(slot.Id, 1));
        Assert.False(await TakeAsync(slot.Id, 1));

        Assert.Equal(3, await ReservedAsync(slot.Id));
    }

    [LocalDbFact]
    public async Task CancelledTermTakesNoPlaces()
    {
        var slot = await SlotAsync(capacity: 3);
        await using (var db = await DbAsync())
        {
            var stored = await db.Slots.SingleAsync(s => s.Id == slot.Id);
            stored.Cancel(null);
            await db.SaveChangesAsync();
        }

        Assert.False(await TakeAsync(slot.Id, 1));
        Assert.Equal(0, await ReservedAsync(slot.Id));
    }

    [LocalDbFact]
    public async Task ReturnedPlacesAreFreeAgain()
    {
        var slot = await SlotAsync(capacity: 3);
        Assert.True(await TakeAsync(slot.Id, 3));

        await using (var work = await Units.BeginAsync())
        {
            await work.Reservations.ReturnSlotPlacesAsync(slot.Id, 2);
            await Assert.ThrowsAsync<InvalidOperationException>(() => work.Reservations.ReturnSlotPlacesAsync(slot.Id, 2));
        }

        Assert.Equal(1, await ReservedAsync(slot.Id));
        Assert.True(await TakeAsync(slot.Id, 2));
    }

    [LocalDbFact]
    public async Task ConcurrentReservationsDoNotOverbook()
    {
        var slot = await SlotAsync(capacity: 5);

        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => Units.TransactionAsync(async work =>
            await work.Reservations.TryTakeSlotPlacesAsync(slot.Id, 1) ? Result.Success : Result.Fail(AppErrors.NoPlaces)))));

        Assert.Equal(5, results.Count(r => r.Succeeded));
        Assert.All(results.Where(r => !r.Succeeded), r => Assert.Equal(AppErrors.NoPlaces, r.Error));
        Assert.Equal(5, await ReservedAsync(slot.Id));
    }

    [LocalDbFact]
    public async Task FailedTransactionGivesPlacesBack()
    {
        var slot = await SlotAsync(capacity: 3);

        var result = await Units.TransactionAsync(async work =>
        {
            Assert.True(await work.Reservations.TryTakeSlotPlacesAsync(slot.Id, 2));
            return Result.Fail(AppErrors.Concurrency);
        });

        Assert.False(result.Succeeded);
        Assert.Equal(0, await ReservedAsync(slot.Id));
    }

    [LocalDbFact]
    public async Task ReservationAndPlacesAreSavedTogether()
    {
        var slot = await SlotAsync(capacity: 3);
        await using var db = await DbAsync();
        var userId = await TestData.AdminIdAsync(db);
        Reservation? added = null;

        var result = await Units.TransactionAsync(async work =>
        {
            if (!await work.Reservations.TryTakeSlotPlacesAsync(slot.Id, Two.Participants))
            {
                return Result.Fail(AppErrors.NoPlaces);
            }

            added = Reservation.Create(userId, slot, Two, TestData.Now);
            work.Reservations.Add(added);
            return await work.SaveAsync();
        });

        Assert.True(result.Succeeded);
        Assert.Equal(2, await ReservedAsync(slot.Id));
        await using var work = await Units.BeginAsync();
        var stored = await work.Reservations.FindAsync(added!.Id);
        Assert.Equal((userId, slot.Id, 2), (stored!.UserId, stored.SlotId, stored.Places));
    }

    [LocalDbFact]
    public async Task WaitlistReadsOnlyWaitingEntriesInOrder()
    {
        var slot = await SlotAsync(capacity: 3);
        var first = await TestUsers.CreateAsync(fixture.Services, "Ala", "Pierwsza");
        var gone = await TestUsers.CreateAsync(fixture.Services, "Bea", "Wypisana");
        var second = await TestUsers.CreateAsync(fixture.Services, "Cel", "Druga");
        await using (var db = await DbAsync())
        {
            var left = WaitlistEntry.Create(gone.Id, slot, Two, TestData.Now.AddMinutes(-20));
            left.Leave(TestData.Now);
            db.WaitlistEntries.AddRange(
                WaitlistEntry.Create(second.Id, slot, Two, TestData.Now.AddMinutes(-10)),
                left,
                WaitlistEntry.Create(first.Id, slot, Two, TestData.Now.AddMinutes(-30)));
            await db.SaveChangesAsync();
        }

        await using var work = await Units.BeginAsync();
        var waiting = await work.Waitlist.WaitingForSlotAsync(slot.Id);

        Assert.Equal([first.Id, second.Id], waiting.Select(e => e.UserId));
        Assert.Null(await work.Waitlist.FindWaitingAsync(gone.Id, slot.Id));
        Assert.Equal(second.Id, (await work.Waitlist.FindWaitingAsync(second.Id, slot.Id))!.UserId);
        Assert.Contains(slot.Id, await work.Waitlist.SlotsWithWaitingAsync(1000));
    }

    [LocalDbFact]
    public async Task LeavingAndClosingTheSameEntryCannotBothSucceed()
    {
        var slot = await SlotAsync(capacity: 3);
        var user = await TestUsers.CreateAsync(fixture.Services, "Dora", "Czekająca");
        int entryId;
        await using (var db = await DbAsync())
        {
            var entry = WaitlistEntry.Create(user.Id, slot, Two, TestData.Now);
            db.WaitlistEntries.Add(entry);
            await db.SaveChangesAsync();
            entryId = entry.Id;
        }

        await using var leaving = await Units.BeginAsync();
        await using var worker = await Units.BeginAsync();
        var toLeave = (await leaving.Waitlist.FindAsync(entryId))!;
        var toClose = (await worker.Waitlist.FindAsync(entryId))!;
        toLeave.Leave(TestData.Now);
        toClose.Expire(TestData.Now);

        Assert.True((await leaving.SaveAsync()).Succeeded);
        Assert.False((await worker.SaveAsync()).Succeeded);
    }

    [LocalDbFact]
    public async Task DeletedAccountLeavesReservationWithoutPersonAndRemovesWaitlist()
    {
        var slot = await SlotAsync(capacity: 3);
        var user = await TestUsers.CreateAsync(fixture.Services, "Ewa", "Rezerwująca");
        int reservationId;
        await using (var db = await DbAsync())
        {
            var reservation = Reservation.Create(user.Id, slot, Two, TestData.Now);
            db.Reservations.Add(reservation);
            db.WaitlistEntries.Add(WaitlistEntry.Create(user.Id, slot, Two, TestData.Now));
            await db.SaveChangesAsync();
            reservationId = reservation.Id;
        }

        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await users.DeleteAsync((await users.FindByIdAsync(user.Id))!)).Succeeded);
        }

        await using var fresh = await DbAsync();
        Assert.Null((await fresh.Reservations.AsNoTracking().SingleAsync(r => r.Id == reservationId)).UserId);
        Assert.False(await fresh.WaitlistEntries.AnyAsync(w => w.SlotId == slot.Id));
    }
}