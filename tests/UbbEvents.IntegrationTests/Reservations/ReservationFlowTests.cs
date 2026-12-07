using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Programme;
using UbbEvents.Application.Reservations;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Privacy;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Reservations;

[Collection(DatabaseCollection.Name)]
public sealed class ReservationFlowTests(DatabaseFixture fixture)
{
    private static readonly ReservationDetails Two = new(ReservationKind.Private, 2);

    private async Task<AppDbContext> DbAsync() =>
        await fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    private async Task<Slot> OpenSlotAsync()
    {
        await using var db = await DbAsync();
        var (edition, mainEvent) = await TestData.EditionAsync(db);
        edition.SetTimeWindow(TimeWindowKind.Registration, TestClock.Today.AddDays(-1), TestData.FirstDay.AddDays(-1));
        edition.Publish();
        var offer = await TestData.AcceptedOfferAsync(db, mainEvent);
        var slot = await TestData.SlotAsync(db, offer, mainEvent, capacity: 3);
        offer.FinishPlanning(1, "coordinator-1", TestData.Now);
        await db.SaveChangesAsync();
        return slot;
    }

    private async Task<T> AsAsync<T>(string userId, Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin(userId);
        return await action(scope.ServiceProvider);
    }

    private Task<Result<int>> ReserveAsync(string userId, int slotId, int places = 2) =>
        AsAsync(userId, s => s.GetRequiredService<ReserveSlot>().ExecuteAsync(
            new ReserveSlotInput(slotId, new ReservationDetails(ReservationKind.Private, places), ClauseAccepted: true)));

    private async Task<int> ReservedAsync(int slotId)
    {
        await using var db = await DbAsync();
        return await db.Slots.AsNoTracking().Where(s => s.Id == slotId).Select(s => s.ReservedPlaces).SingleAsync();
    }

    [LocalDbFact]
    public async Task ReservationIsListedChangedAndCancelled()
    {
        var slot = await OpenSlotAsync();
        var user = await TestUsers.CreateAsync(fixture.Services, "Ewa", "Rezerwująca", confirmed: true);

        var reserved = await ReserveAsync(user.Id, slot.Id);
        Assert.True(reserved.Succeeded);
        Assert.Equal(AppErrors.NoPlaces, (await ReserveAsync(user.Id, slot.Id)).Error);
        Assert.Equal(2, await ReservedAsync(slot.Id));

        var mine = await AsAsync(user.Id, s => s.GetRequiredService<ListMyReservations>().ExecuteAsync());
        var item = Assert.Single(mine);
        Assert.Equal((reserved.Value, "Drukowanie 3D", 2, true), (item.Row.Id, item.Row.Title, item.Row.Participants, item.CanChange));

        var changed = await AsAsync(user.Id, s => s.GetRequiredService<ChangeReservation>().ExecuteAsync(
            new ChangeReservationInput(reserved.Value, new ReservationDetails(ReservationKind.Private, 3))));
        Assert.True(changed.Succeeded);
        Assert.Equal(3, await ReservedAsync(slot.Id));

        var form = await AsAsync(user.Id, s => s.GetRequiredService<GetReservationForm>().ExecuteAsync(slot.Id));
        Assert.Equal((1, 0, ReserveBlocker.Full), (form!.MyActiveReservations, form.FreePlaces, form.Blocker));

        Assert.True((await AsAsync(user.Id, s => s.GetRequiredService<CancelReservation>().ExecuteAsync(reserved.Value))).Succeeded);
        Assert.Equal(0, await ReservedAsync(slot.Id));
        var after = await AsAsync(user.Id, s => s.GetRequiredService<GetReservationForm>().ExecuteAsync(slot.Id));
        Assert.Equal((0, 3, ReserveBlocker.None), (after!.MyActiveReservations, after.FreePlaces, after.Blocker));

        await using var db = await DbAsync();
        Assert.Equal(ReservationStatus.CancelledByUser, (await db.Reservations.AsNoTracking().SingleAsync(r => r.Id == reserved.Value)).Status);
        Assert.Equal(2, await db.OutgoingEmails.CountAsync(e => e.To == user.Email));
        var consent = await db.Consents.AsNoTracking().SingleAsync(c => c.ReservationId == reserved.Value);
        Assert.Equal((user.Id, ConsentContext.Reservation), (consent.UserId, consent.Context));
    }

    [LocalDbFact]
    public async Task OtherAccountCannotTouchTheReservation()
    {
        var slot = await OpenSlotAsync();
        var owner = await TestUsers.CreateAsync(fixture.Services, "Ewa", "Właścicielka", confirmed: true);
        var other = await TestUsers.CreateAsync(fixture.Services, "Jan", "Obcy", confirmed: true);
        var reserved = await ReserveAsync(owner.Id, slot.Id);

        var cancelled = await AsAsync(other.Id, s => s.GetRequiredService<CancelReservation>().ExecuteAsync(reserved.Value));

        Assert.Equal(AppErrors.NotFound, cancelled.Error);
        Assert.Empty(await AsAsync(other.Id, s => s.GetRequiredService<ListMyReservations>().ExecuteAsync()));
        Assert.Equal(2, await ReservedAsync(slot.Id));
    }

    [LocalDbFact]
    public async Task UnscheduledOfferIsNotReservable()
    {
        await using var db = await DbAsync();
        var (edition, mainEvent) = await TestData.EditionAsync(db);
        edition.SetTimeWindow(TimeWindowKind.Registration, TestClock.Today.AddDays(-1), TestData.FirstDay.AddDays(-1));
        edition.Publish();
        var offer = await TestData.AcceptedOfferAsync(db, mainEvent);
        var slot = await TestData.SlotAsync(db, offer, mainEvent, capacity: 3);
        var user = await TestUsers.CreateAsync(fixture.Services, "Ewa", "Za wcześnie", confirmed: true);

        Assert.Equal(AppErrors.NotFound, (await ReserveAsync(user.Id, slot.Id)).Error);
        Assert.Equal(0, await ReservedAsync(slot.Id));
    }

    [LocalDbFact]
    public async Task OrganizerSeesChangesAndCancelsTheReservation()
    {
        var slot = await OpenSlotAsync();
        var user = await TestUsers.CreateAsync(fixture.Services, "Ewa", "Zapisana", confirmed: true);
        var reserved = await ReserveAsync(user.Id, slot.Id);
        int mainEventId;
        await using (var db = await DbAsync())
        {
            mainEventId = (await db.Offers.SingleAsync(o => o.Id == slot.OfferId)).MainEventId;
        }

        var panel = await AsAsync("admin", s => s.GetRequiredService<ListReservationTerms>().ExecuteAsync(mainEventId));
        var row = Assert.Single(panel.Terms);
        Assert.Equal((slot.Id, 3, 2, 1), (row.SlotId, row.Capacity, row.ReservedPlaces, row.ActiveReservations));

        var term = await AsAsync("admin", s => s.GetRequiredService<GetReservationTerm>().ExecuteAsync(slot.Id));
        var person = Assert.Single(term!.Reservations);
        Assert.Equal((reserved.Value, "Ewa Zapisana", user.Email, 2), (person.Id, person.PersonName, person.Email, person.Places));

        var changed = await AsAsync("admin", s => s.GetRequiredService<ChangeReservationCounts>().ExecuteAsync(
            new ChangeCountsInput(reserved.Value, 3, 0, "Dostawiliśmy krzesło.")));
        Assert.True(changed.Succeeded);
        Assert.Equal(3, await ReservedAsync(slot.Id));

        var cancelled = await AsAsync("admin", s => s.GetRequiredService<CancelReservationByOrganizer>().ExecuteAsync(
            new OrganizerCancelInput(reserved.Value, "Prowadzący zachorował.")));
        Assert.True(cancelled.Succeeded);
        Assert.Equal(0, await ReservedAsync(slot.Id));

        var after = await AsAsync("admin", s => s.GetRequiredService<ListReservationTerms>().ExecuteAsync(mainEventId));
        Assert.Equal((0, 0), (after.Terms[0].ReservedPlaces, after.Terms[0].ActiveReservations));

        await using var check = await DbAsync();
        var stored = await check.Reservations.AsNoTracking().SingleAsync(r => r.Id == reserved.Value);
        Assert.Equal((ReservationStatus.CancelledByOrganizer, "Prowadzący zachorował."), (stored.Status, stored.CancellationNote));
        Assert.Equal(3, await check.OutgoingEmails.CountAsync(e => e.To == user.Email));
    }

    [LocalDbFact]
    public async Task ReservationsOnCancelledTermAreCancelledWithoutReturningPlaces()
    {
        var slot = await OpenSlotAsync();
        var user = await TestUsers.CreateAsync(fixture.Services, "Iza", "Odwołana", confirmed: true);
        var other = await TestUsers.CreateAsync(fixture.Services, "Ula", "Odwołana", confirmed: true);
        var first = await ReserveAsync(user.Id, slot.Id, places: 1);
        var second = await ReserveAsync(other.Id, slot.Id, places: 1);
        await using (var db = await DbAsync())
        {
            (await db.Slots.SingleAsync(s => s.Id == slot.Id)).Cancel("Prowadzący zachorował.");
            await db.SaveChangesAsync();
        }

        var byOwner = await AsAsync(user.Id, s => s.GetRequiredService<CancelReservation>().ExecuteAsync(first.Value));
        var changed = await AsAsync("admin", s => s.GetRequiredService<ChangeReservationCounts>().ExecuteAsync(
            new ChangeCountsInput(second.Value, 2, 0, null)));
        var byOrganizer = await AsAsync("admin", s => s.GetRequiredService<CancelReservationByOrganizer>().ExecuteAsync(
            new OrganizerCancelInput(second.Value, null)));

        Assert.True(byOwner.Succeeded);
        Assert.True(byOrganizer.Succeeded);
        Assert.Equal(DomainErrors.SlotCancelled, changed.Error);
        Assert.Equal(0, await ReservedAsync(slot.Id));
    }

    [LocalDbFact]
    public async Task SimultaneousPrivateBookingsOfOneAccountGiveOneReservation()
    {
        var slot = await OpenSlotAsync();
        var user = await TestUsers.CreateAsync(fixture.Services, "Iga", "Szybka", confirmed: true);

        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(() => ReserveAsync(user.Id, slot.Id, places: 1))));

        Assert.Single(results, r => r.Succeeded);
        Assert.All(results.Where(r => !r.Succeeded), r => Assert.Equal(AppErrors.PrivateReservationExists, r.Error));
        Assert.Equal(1, await ReservedAsync(slot.Id));
    }

    [LocalDbFact]
    public async Task OnlyActivePrivateReservationOfTheSameAccountAndTermBlocks()
    {
        var slot = await OpenSlotAsync();
        var otherSlot = await OpenSlotAsync();
        var user = await TestUsers.CreateAsync(fixture.Services, "Ewa", "Jedna", confirmed: true);
        var other = await TestUsers.CreateAsync(fixture.Services, "Ada", "Druga", confirmed: true);
        var first = await ReserveAsync(user.Id, slot.Id, places: 1);

        Assert.Equal(AppErrors.PrivateReservationExists, (await ReserveAsync(user.Id, slot.Id, places: 1)).Error);
        Assert.True((await ReserveAsync(user.Id, otherSlot.Id, places: 1)).Succeeded);
        Assert.True((await ReserveAsync(other.Id, slot.Id, places: 1)).Succeeded);
        Assert.True((await AsAsync(user.Id, s => s.GetRequiredService<CancelReservation>().ExecuteAsync(first.Value))).Succeeded);
        Assert.True((await ReserveAsync(user.Id, slot.Id, places: 1)).Succeeded);
        Assert.Equal(2, await ReservedAsync(slot.Id));
    }

    [LocalDbFact]
    public async Task FreedPlacesGoToTheWaitingEntry()
    {
        var slot = await OpenSlotAsync();
        var owner = await TestUsers.CreateAsync(fixture.Services, "Ola", "Pierwsza", confirmed: true);
        var waiting = await TestUsers.CreateAsync(fixture.Services, "Jan", "Czekający", confirmed: true);
        var full = await ReserveAsync(owner.Id, slot.Id, places: 3);
        var input = new ReserveSlotInput(slot.Id, Two, ClauseAccepted: true);

        var joined = await AsAsync(waiting.Id, s => s.GetRequiredService<JoinWaitlist>().ExecuteAsync(input));
        var again = await AsAsync(waiting.Id, s => s.GetRequiredService<JoinWaitlist>().ExecuteAsync(input));
        Assert.True(joined.Succeeded);
        Assert.Equal(AppErrors.AlreadyOnWaitlist, again.Error);

        Assert.True((await AsAsync(owner.Id, s => s.GetRequiredService<CancelReservation>().ExecuteAsync(full.Value))).Succeeded);
        await using (var db = await DbAsync())
        {
            await db.WaitlistEntries.Where(w => w.SlotId != slot.Id).ExecuteDeleteAsync();
        }

        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            using var system = TestActors.AsSystem();
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<ProcessWaitlist>().ExecuteAsync());
        }

        Assert.Equal(2, await ReservedAsync(slot.Id));
        await using var check = await DbAsync();
        var entry = await check.WaitlistEntries.AsNoTracking().SingleAsync(e => e.Id == joined.Value);
        var booked = await check.Reservations.AsNoTracking().SingleAsync(r => r.Id == entry.ReservationId);
        Assert.Equal((WaitlistStatus.Booked, waiting.Id, 2), (entry.Status, booked.UserId, booked.Places));
        Assert.Equal(1, await check.OutgoingEmails.CountAsync(e => e.To == waiting.Email));
    }

    [LocalDbFact]
    public async Task QueuePositionAndWaitingCountFollowTheList()
    {
        var slot = await OpenSlotAsync();
        var owner = await TestUsers.CreateAsync(fixture.Services, "Ola", "Pełna", confirmed: true);
        var first = await TestUsers.CreateAsync(fixture.Services, "Jan", "Pierwszy", confirmed: true);
        var second = await TestUsers.CreateAsync(fixture.Services, "Ewa", "Druga", confirmed: true);
        await ReserveAsync(owner.Id, slot.Id, places: 3);
        var input = new ReserveSlotInput(slot.Id, Two, ClauseAccepted: true);
        var joined = await AsAsync(first.Id, s => s.GetRequiredService<JoinWaitlist>().ExecuteAsync(input));
        await AsAsync(second.Id, s => s.GetRequiredService<JoinWaitlist>().ExecuteAsync(input));
        var queries = fixture.Services.GetRequiredService<IReservationQueries>();
        var programme = fixture.Services.GetRequiredService<IProgramQueries>();
        var today = TestClock.Today;

        Assert.Equal(2, Assert.Single(await queries.MyWaitlistAsync(second.Id)).Position);
        Assert.Equal(2, (await programme.ActivityAsync(slot.OfferId, today))!.Waiting[slot.Id]);

        Assert.True((await AsAsync(first.Id, s => s.GetRequiredService<LeaveWaitlist>().ExecuteAsync(joined.Value))).Succeeded);

        Assert.Empty(await queries.MyWaitlistAsync(first.Id));
        var mine = Assert.Single(await queries.MyWaitlistAsync(second.Id));
        Assert.Equal((slot.Id, 2, 1), (mine.SlotId, mine.Places, mine.Position));
        Assert.Equal(1, (await programme.ActivityAsync(slot.OfferId, today))!.Waiting[slot.Id]);
    }

    [LocalDbFact]
    public async Task DeletedAccountReleasesItsReservations()
    {
        var upcoming = await OpenSlotAsync();
        var past = await OpenSlotAsync();
        var user = await TestUsers.CreateAsync(fixture.Services, "Ola", "Odchodząca", confirmed: true);
        var future = await ReserveAsync(user.Id, upcoming.Id);
        var old = await ReserveAsync(user.Id, past.Id, places: 1);
        await using (var db = await DbAsync())
        {
            var yesterday = TestClock.Today.AddDays(-1);
            await db.Slots.Where(s => s.Id == past.Id).ExecuteUpdateAsync(set => set.SetProperty(s => s.Date, yesterday));
            Assert.True(await db.OutgoingEmails.AnyAsync(e => e.To == user.Email));
        }

        await AsAsync(user.Id, async s =>
        {
            await s.GetRequiredService<IAccountIdentity>().DeleteAsync(user.Id);
            return true;
        });

        Assert.Equal((0, 1), (await ReservedAsync(upcoming.Id), await ReservedAsync(past.Id)));
        await using var check = await DbAsync();
        var stored = await check.Reservations.AsNoTracking()
            .Where(r => r.Id == future.Value || r.Id == old.Value)
            .ToDictionaryAsync(r => r.Id);
        Assert.Equal((ReservationStatus.CancelledByUser, null), (stored[future.Value].Status, stored[future.Value].UserId));
        Assert.Equal((ReservationStatus.Confirmed, null), (stored[old.Value].Status, stored[old.Value].UserId));
        Assert.False(await check.OutgoingEmails.AnyAsync(e => e.To == user.Email));
        Assert.False(await check.Accounts.AnyAsync(a => a.Id == user.Id));
    }
}