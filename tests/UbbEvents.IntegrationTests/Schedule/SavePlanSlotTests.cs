using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Schedule;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Locations;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Schedule;

[Collection(DatabaseCollection.Name)]
public sealed class SavePlanSlotTests(DatabaseFixture fixture)
{
    private static readonly TimeOnly Ten = new(10, 0);
    private static readonly TimeOnly Noon = new(12, 0);

    private Task<AppDbContext> DbAsync() => fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    private async Task<SlotSaveResult> SaveAsync(int offerId, int? slotId, SlotInput input, bool acceptCapacity = false) =>
        await SaveAsGivenAsync(offerId, slotId, await WithVersionAsync(slotId, input), acceptCapacity);

    private async Task<SlotSaveResult> SaveAsGivenAsync(int offerId, int? slotId, SlotInput input, bool acceptCapacity = false)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        return await scope.ServiceProvider.GetRequiredService<SavePlanSlot>()
            .ExecuteAsync(offerId, slotId, input, new SlotSaveOptions(acceptCapacity));
    }

    private async Task<SlotInput> WithVersionAsync(int? slotId, SlotInput input)
    {
        await using var db = await DbAsync();
        return slotId is null || input.Version is not null
            ? input
            : input with { Version = SlotItem.VersionOf(await db.Slots.SingleAsync(s => s.Id == slotId)) };
    }

    private async Task<Result> FinishAsync(int offerId)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        return await scope.ServiceProvider.GetRequiredService<FinishPlanning>().ExecuteAsync(offerId);
    }

    private static async Task<int> RoomAsync(AppDbContext db, int? capacity = null)
    {
        var building = await db.Buildings.OrderBy(x => x.Id).FirstAsync();
        var room = Location.CreatePermanent(building.Id, "Sala " + Guid.NewGuid().ToString("N")[..10], capacity);
        db.Locations.Add(room);
        await db.SaveChangesAsync();
        return room.Id;
    }

    private static async Task<(Offer Offer, string Email)> OfferOfAuthorAsync(
        AppDbContext db, MainEvent mainEvent, int repetitions, string? leaderEmail = null)
    {
        var email = $"{Guid.NewGuid():N}@test.local";
        var author = TestUsers.Add(db, "Ewa", "Autorka", email);
        var type = await db.ActivityTypes.SingleAsync(t => t.NamePl == "Warsztat");
        var content = new OfferContent(
            mainEvent.Id, type.Id, null, (await db.ScienceFields.OrderBy(x => x.Id).FirstAsync()).Id, (await db.TargetGroups.OrderBy(x => x.Id).FirstAsync()).Id,
            "Druk 3D", "Opis.", 120, repetitions, 20, null, null);
        var offer = Offer.Create(
            author.Id, content, type, [new OfferLeaderData(null, "Jan", "Kowal", leaderEmail ?? $"{Guid.NewGuid():N}@example.com")], [], TestData.Now);
        offer.Submit(type, author.Id, TestData.Now);
        offer.Decide(OfferDecision.Accept, null, "coordinator-1", TestData.Now);
        db.Offers.Add(offer);
        await db.SaveChangesAsync();
        return (offer, email);
    }

    private static SlotInput At(int room, TimeOnly? start = null, int? capacity = null, string? version = null, int day = 0) =>
        new(TestData.FirstDay.AddDays(day), start ?? Ten, null, room, capacity, ReservationKinds.All, version);

    [LocalDbFact]
    public async Task OfferIsScheduledWithLastDeclaredSlotAndAuthorGetsOneEmail()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, email) = await OfferOfAuthorAsync(db, mainEvent, 2);
        var room = await RoomAsync(db);

        Assert.True((await SaveAsync(offer.Id, null, At(room))).Succeeded);
        Assert.Equal(OfferStatus.Accepted, (await db.Offers.AsNoTracking().SingleAsync(o => o.Id == offer.Id)).Status);
        Assert.False(await db.OutgoingEmails.AnyAsync(e => e.To == email));

        Assert.True((await SaveAsync(offer.Id, null, At(room, Noon))).Succeeded);

        Assert.Equal(OfferStatus.Scheduled, (await db.Offers.AsNoTracking().SingleAsync(o => o.Id == offer.Id)).Status);
        var message = await db.OutgoingEmails.AsNoTracking().SingleAsync(e => e.To == email);
        Assert.StartsWith(EmailKinds.OfferScheduled, message.Subject, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task OfferTermsForTheAuthorEmailComeInOrderWithTheirPlace()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, _) = await OfferOfAuthorAsync(db, mainEvent, 2);
        var room = await RoomAsync(db);
        var name = await db.Locations.AsNoTracking().Where(l => l.Id == room).Select(l => l.Name).SingleAsync();
        Assert.True((await SaveAsync(offer.Id, null, At(room, Noon))).Succeeded);
        Assert.True((await SaveAsync(offer.Id, null, At(room))).Succeeded);

        await using var work = await fixture.Services.GetRequiredService<IUnitOfWorkFactory>().BeginAsync();
        var terms = await work.Slots.TermsAsync(offer.Id);

        Assert.Equal([Ten, Noon], terms.Select(t => t.StartTime));
        Assert.All(terms, t => Assert.EndsWith(", " + name, t.Place, StringComparison.Ordinal));
    }

    [LocalDbFact]
    public async Task RoomConflictIsBlockedAndDescribed()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (first, _) = await OfferOfAuthorAsync(db, mainEvent, 1);
        var (second, _) = await OfferOfAuthorAsync(db, mainEvent, 1);
        var room = await RoomAsync(db);
        await SaveAsync(first.Id, null, At(room));

        var result = await SaveAsync(second.Id, null, At(room, new TimeOnly(11, 0)));

        Assert.Equal(AppErrors.SlotConflict, result.Error);
        var conflict = Assert.Single(result.Conflicts);
        Assert.Equal((SlotConflictKind.Location, "Druk 3D", Ten, Noon), (conflict.Kind, conflict.OfferTitle, conflict.StartTime, conflict.EndTime));
        Assert.False(await db.Slots.AnyAsync(s => s.OfferId == second.Id));
    }

    [LocalDbFact]
    public async Task SlotsThatOnlyTouchDoNotCollide()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (first, _) = await OfferOfAuthorAsync(db, mainEvent, 1);
        var (second, _) = await OfferOfAuthorAsync(db, mainEvent, 1);
        var room = await RoomAsync(db);
        await SaveAsync(first.Id, null, At(room));

        Assert.True((await SaveAsync(second.Id, null, At(room, Noon))).Succeeded);
    }

    [LocalDbFact]
    public async Task LeaderCannotBeInTwoRoomsAtOnce()
    {
        var leader = $"{Guid.NewGuid():N}@example.com";
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (first, _) = await OfferOfAuthorAsync(db, mainEvent, 1, leader);
        var (second, _) = await OfferOfAuthorAsync(db, mainEvent, 1, leader.ToUpperInvariant());
        await SaveAsync(first.Id, null, At(await RoomAsync(db)));

        var result = await SaveAsync(second.Id, null, At(await RoomAsync(db)));

        Assert.Equal(AppErrors.SlotConflict, result.Error);
        var conflict = Assert.Single(result.Conflicts);
        Assert.Equal((SlotConflictKind.Leader, "Jan Kowal"), (conflict.Kind, conflict.LeaderName));
    }

    [LocalDbFact]
    public async Task CancelledSlotDoesNotBlockTheRoom()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (first, _) = await OfferOfAuthorAsync(db, mainEvent, 1);
        var (second, _) = await OfferOfAuthorAsync(db, mainEvent, 1);
        var room = await RoomAsync(db);
        await SaveAsync(first.Id, null, At(room));
        var slot = await db.Slots.SingleAsync(s => s.OfferId == first.Id);
        slot.Cancel(null);
        await db.SaveChangesAsync();

        Assert.True((await SaveAsync(second.Id, null, At(room))).Succeeded);
    }

    [LocalDbFact]
    public async Task LimitAboveRoomCapacityNeedsConfirmation()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, _) = await OfferOfAuthorAsync(db, mainEvent, 1);
        var room = await RoomAsync(db, capacity: 10);

        var warned = await SaveAsync(offer.Id, null, At(room));
        var accepted = await SaveAsync(offer.Id, null, At(room), acceptCapacity: true);

        Assert.Equal((AppErrors.CapacityExceedsRoom, (int?)10), (warned.Error, warned.RoomCapacity));
        Assert.True(accepted.Succeeded);
        Assert.Equal(20, (await db.Slots.AsNoTracking().SingleAsync(s => s.OfferId == offer.Id)).Capacity);
    }

    [LocalDbFact]
    public async Task TermCannotBePlannedOrMovedToAPastDay()
    {
        await using var db = await DbAsync();
        var (past, today) = (TestClock.Today.AddDays(-2), TestClock.Today);
        var edition = Edition.Create("Trwająca " + Guid.NewGuid().ToString("N")[..8], null, null, null, past, today.AddDays(5));
        var mainEvent = edition.AddMainEvent("Piknik", null, null, null, past, today.AddDays(5));
        db.Editions.Add(edition);
        await db.SaveChangesAsync();
        var (offer, _) = await OfferOfAuthorAsync(db, mainEvent, 3);
        var room = await RoomAsync(db);
        SlotInput On(DateOnly day, int? capacity = null) => new(day, Ten, null, room, capacity);

        Assert.Equal(DomainErrors.SlotInPast, (await SaveAsync(offer.Id, null, On(past))).Error);
        Assert.Equal(DomainErrors.SlotInPast, (await SaveAsync(offer.Id, null, On(today.AddDays(-1)))).Error);
        Assert.True((await SaveAsync(offer.Id, null, On(today))).Succeeded);
        var planned = await db.Slots.AsNoTracking().SingleAsync(s => s.OfferId == offer.Id);
        Assert.Equal(DomainErrors.SlotInPast, (await SaveAsync(offer.Id, planned.Id, On(past))).Error);

        var held = Slot.Plan(offer, mainEvent, new SlotTerm(past, Ten, null, room, 10));
        db.Slots.Add(held);
        await db.SaveChangesAsync();
        Assert.True((await SaveAsync(offer.Id, held.Id, On(past, capacity: 15))).Succeeded);
        Assert.Equal(15, (await db.Slots.AsNoTracking().SingleAsync(s => s.Id == held.Id)).Capacity);
    }

    [LocalDbFact]
    public async Task ChangeMadeMeanwhileIsNotOverwritten()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, _) = await OfferOfAuthorAsync(db, mainEvent, 2);
        var room = await RoomAsync(db);
        await SaveAsync(offer.Id, null, At(room));
        var slot = await db.Slots.AsNoTracking().SingleAsync(s => s.OfferId == offer.Id);
        var seen = SlotItem.VersionOf(slot);
        await SaveAsync(offer.Id, slot.Id, At(room, Noon, version: seen));

        var late = await SaveAsync(offer.Id, slot.Id, At(room, new TimeOnly(14, 0), version: seen));

        Assert.Equal(AppErrors.Concurrency, late.Error);
        Assert.Equal(AppErrors.Concurrency, (await SaveAsGivenAsync(offer.Id, slot.Id, At(room, new TimeOnly(14, 0)))).Error);
        Assert.Equal(Noon, (await db.Slots.AsNoTracking().SingleAsync(s => s.Id == slot.Id)).StartTime);
    }

    [LocalDbFact]
    public async Task AfterSchedulingNewAndMovedSlotsNotifyButLimitChangeDoesNot()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, email) = await OfferOfAuthorAsync(db, mainEvent, 1);
        var room = await RoomAsync(db);
        await SaveAsync(offer.Id, null, At(room));
        var slot = await db.Slots.AsNoTracking().SingleAsync(s => s.OfferId == offer.Id);

        await SaveAsync(offer.Id, slot.Id, At(room, capacity: 15));
        Assert.Equal(1, await db.OutgoingEmails.CountAsync(e => e.To == email));

        await SaveAsync(offer.Id, slot.Id, At(room, Noon, capacity: 15));
        await SaveAsync(offer.Id, null, At(room, new TimeOnly(15, 0)));

        var subjects = await db.OutgoingEmails.AsNoTracking().Where(e => e.To == email).Select(e => e.Subject).ToListAsync();
        Assert.Equal(3, subjects.Count);
        Assert.Equal(2, subjects.Count(s => s.StartsWith(EmailKinds.OfferTermsChanged, StringComparison.Ordinal)));
    }

    [LocalDbFact]
    public async Task PlanningOwnOfferSendsNoEmail()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, email) = await OfferOfAuthorAsync(db, mainEvent, 2);
        var room = await RoomAsync(db);

        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin(offer.AuthorId);
        var empty = await scope.ServiceProvider.GetRequiredService<FinishPlanning>().ExecuteAsync(offer.Id);
        var saved = await scope.ServiceProvider.GetRequiredService<SavePlanSlot>()
            .ExecuteAsync(offer.Id, null, At(room), new SlotSaveOptions());
        var finished = await scope.ServiceProvider.GetRequiredService<FinishPlanning>().ExecuteAsync(offer.Id);

        Assert.Equal(DomainErrors.ScheduleEmpty, empty.Error);
        Assert.True(saved.Succeeded);
        Assert.True(finished.Succeeded);
        Assert.False(await db.OutgoingEmails.AnyAsync(e => e.To == email));
    }

    [LocalDbFact]
    public async Task FinishingWithFewerSlotsSchedulesAndNotifies()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, email) = await OfferOfAuthorAsync(db, mainEvent, 3);
        await SaveAsync(offer.Id, null, At(await RoomAsync(db)));

        var finished = await FinishAsync(offer.Id);

        Assert.True(finished.Succeeded);
        Assert.Equal(OfferStatus.Scheduled, (await db.Offers.AsNoTracking().SingleAsync(o => o.Id == offer.Id)).Status);
        var message = await db.OutgoingEmails.AsNoTracking().SingleAsync(e => e.To == email);
        Assert.StartsWith(EmailKinds.OfferScheduled, message.Subject, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task SlotWithReservationIsNotMovedWithoutConfirmation()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, _) = await OfferOfAuthorAsync(db, mainEvent, 1);
        var room = await RoomAsync(db);
        await SaveAsync(offer.Id, null, At(room));
        var slot = await db.Slots.SingleAsync(s => s.OfferId == offer.Id);
        db.Reservations.Add(Reservation.Create(
            await TestData.AdminIdAsync(db), slot, new ReservationDetails(ReservationKind.Private, 2), TestData.Now));
        await db.SaveChangesAsync();

        var moved = await SaveAsync(offer.Id, slot.Id, At(room, Noon));
        var limit = await SaveAsync(offer.Id, slot.Id, At(room, capacity: 5));

        Assert.Equal(AppErrors.MoveNeedsConfirmation, moved.Error);
        Assert.True(limit.Succeeded);
    }

    [LocalDbFact]
    public async Task LimitIsNotRemovedFromTermWithReservations()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var author = TestUsers.Add(db, "Ewa", "Autorka", $"{Guid.NewGuid():N}@test.local");
        var stand = await db.ActivityTypes.SingleAsync(t => t.NamePl == "Stoisko");
        var content = new OfferContent(
            mainEvent.Id, stand.Id, null, (await db.ScienceFields.OrderBy(x => x.Id).FirstAsync()).Id, (await db.TargetGroups.OrderBy(x => x.Id).FirstAsync()).Id,
            "Stoisko z robotami", "Opis.", null, null, null, null, null);
        var offer = Offer.Create(
            author.Id, content, stand, [new OfferLeaderData(null, "Jan", "Kowal", $"{Guid.NewGuid():N}@example.com")], [], TestData.Now);
        offer.Submit(stand, author.Id, TestData.Now);
        offer.Decide(OfferDecision.Accept, null, "coordinator-1", TestData.Now);
        db.Offers.Add(offer);
        await db.SaveChangesAsync();
        var room = await RoomAsync(db);
        await SaveAsync(offer.Id, null, new SlotInput(TestData.FirstDay, Ten, Noon, room, 10, ReservationKinds.All, null));
        var slot = await db.Slots.SingleAsync(s => s.OfferId == offer.Id);
        db.Reservations.Add(Reservation.Create(
            await TestData.AdminIdAsync(db), slot, new ReservationDetails(ReservationKind.Private, 2), TestData.Now));
        slot.RecountPlaces(2);
        await db.SaveChangesAsync();

        var removed = await SaveAsync(offer.Id, slot.Id, new SlotInput(TestData.FirstDay, Ten, Noon, room, null, ReservationKinds.All, null));

        Assert.Equal(DomainErrors.LimitHasReservations, removed.Error);
        var stored = await db.Slots.AsNoTracking().SingleAsync(s => s.Id == slot.Id);
        Assert.Equal((10, 2), (stored.Capacity, stored.ReservedPlaces));
    }

    [LocalDbFact]
    public async Task ReservedKindCannotBeTurnedOff()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, _) = await OfferOfAuthorAsync(db, mainEvent, repetitions: 1);
        var room = await RoomAsync(db);
        Assert.True((await SaveAsync(offer.Id, null, new SlotInput(TestData.FirstDay, Ten, null, room, 10, ReservationKinds.All, null))).Succeeded);
        var slot = await db.Slots.SingleAsync(s => s.OfferId == offer.Id);
        var user = await TestData.AdminIdAsync(db);
        var cancelled = Reservation.Create(user, slot, new ReservationDetails(ReservationKind.Group, 3, 1, "SP 5"), TestData.Now);
        cancelled.Cancel(byOrganizer: false, null, TestData.Now);
        db.Reservations.AddRange(Reservation.Create(user, slot, new ReservationDetails(ReservationKind.Private, 2), TestData.Now), cancelled);
        slot.RecountPlaces(2);
        await db.SaveChangesAsync();

        SlotInput Kinds(ReservationKinds kinds) => new(TestData.FirstDay, Ten, null, room, 10, kinds, null);
        var closed = await SaveAsync(offer.Id, slot.Id, Kinds(ReservationKinds.None));
        var groups = await SaveAsync(offer.Id, slot.Id, Kinds(ReservationKinds.Group));
        var privateOnly = await SaveAsync(offer.Id, slot.Id, Kinds(ReservationKinds.Private));

        Assert.Equal((DomainErrors.KindHasReservations, DomainErrors.KindHasReservations), (closed.Error, groups.Error));
        Assert.True(privateOnly.Succeeded);
        Assert.Equal(ReservationKinds.Private, (await db.Slots.AsNoTracking().SingleAsync(s => s.Id == slot.Id)).AllowedKinds);
    }

    [LocalDbFact]
    public async Task RoomFromOtherEditionIsNotAvailable()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (other, _) = await TestData.EditionAsync(db);
        var (offer, _) = await OfferOfAuthorAsync(db, mainEvent, 1);
        var temporary = Location.CreateTemporary(other.Id, "Namiot", null);
        db.Locations.Add(temporary);
        await db.SaveChangesAsync();

        Assert.Equal(AppErrors.OptionUnavailable, (await SaveAsync(offer.Id, null, At(temporary.Id))).Error);
    }

    [LocalDbFact]
    public async Task TwoPlannersCannotTakeTheSameRoom()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        for (var round = 0; round < 5; round++)
        {
            var (first, _) = await OfferOfAuthorAsync(db, mainEvent, 1);
            var (second, _) = await OfferOfAuthorAsync(db, mainEvent, 1);
            var room = await RoomAsync(db);

            var results = await Task.WhenAll(
                Task.Run(() => SaveAsync(first.Id, null, At(room))),
                Task.Run(() => SaveAsync(second.Id, null, At(room))));

            Assert.Single(results, r => r.Succeeded);
            Assert.Contains(results, r => r.Error is AppErrors.SlotConflict or AppErrors.Concurrency);
            Assert.Equal(1, await db.Slots.CountAsync(s => s.LocationId == room));
        }
    }
}