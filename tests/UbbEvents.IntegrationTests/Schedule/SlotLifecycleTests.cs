using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Common;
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
public sealed class SlotLifecycleTests(DatabaseFixture fixture)
{
    private static readonly TimeOnly Ten = new(10, 0);
    private static readonly TimeOnly Noon = new(12, 0);

    private Task<AppDbContext> DbAsync() => fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    private async Task<T> AsAdminAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        return await action(scope.ServiceProvider);
    }

    private async Task<SlotSaveResult> SaveAsync(int offerId, int? slotId, SlotInput input, SlotSaveOptions? options = null)
    {
        if (slotId is not null)
        {
            await using var db = await DbAsync();
            input = input with { Version = SlotItem.VersionOf(await db.Slots.SingleAsync(s => s.Id == slotId)) };
        }

        return await AsAdminAsync(s => s.GetRequiredService<SavePlanSlot>().ExecuteAsync(offerId, slotId, input, options ?? new SlotSaveOptions()));
    }

    private Task<Result> CancelAsync(int offerId, int slotId, string? message = null) =>
        AsAdminAsync(s => s.GetRequiredService<CancelPlanSlot>().ExecuteAsync(offerId, slotId, message));

    private Task<Result> RestoreAsync(int offerId, int slotId) =>
        AsAdminAsync(s => s.GetRequiredService<RestorePlanSlot>().ExecuteAsync(offerId, slotId));

    private Task<Result> RemoveAsync(int offerId, int slotId) =>
        AsAdminAsync(s => s.GetRequiredService<RemovePlanSlot>().ExecuteAsync(offerId, slotId));

    private static SlotInput At(int room, TimeOnly? start = null, int day = 0, int? capacity = null) =>
        new(TestData.FirstDay.AddDays(day), start ?? Ten, null, room, capacity);

    private static async Task<int> RoomAsync(AppDbContext db)
    {
        var building = await db.Buildings.OrderBy(x => x.Id).FirstAsync();
        var room = Location.CreatePermanent(building.Id, "Sala " + Guid.NewGuid().ToString("N")[..10], null);
        db.Locations.Add(room);
        await db.SaveChangesAsync();
        return room.Id;
    }

    private static async Task<(string Id, string Email)> UserAsync(AppDbContext db)
    {
        var email = $"{Guid.NewGuid():N}@test.local";
        var user = TestUsers.Add(db, "Olek", "Zapisany", email);
        await db.SaveChangesAsync();
        return (user.Id, email);
    }

    private static async Task<(Offer Offer, string AuthorEmail)> OfferAsync(AppDbContext db, MainEvent mainEvent, int repetitions = 1)
    {
        var (authorId, email) = await UserAsync(db);
        var type = await db.ActivityTypes.SingleAsync(t => t.NamePl == "Warsztat");
        var content = new OfferContent(
            mainEvent.Id, type.Id, null, (await db.ScienceFields.OrderBy(x => x.Id).FirstAsync()).Id, (await db.TargetGroups.OrderBy(x => x.Id).FirstAsync()).Id,
            "Druk 3D", "Opis.", 120, repetitions, 20, null, null);
        var offer = Offer.Create(
            authorId, content, type, [new OfferLeaderData(null, "Jan", "Kowal", $"{Guid.NewGuid():N}@example.com")], [], TestData.Now);
        offer.Submit(type, authorId, TestData.Now);
        offer.Decide(OfferDecision.Accept, null, "coordinator-1", TestData.Now);
        db.Offers.Add(offer);
        await db.SaveChangesAsync();
        return (offer, email);
    }

    private async Task<Slot> PlannedAsync(AppDbContext db, Offer offer, int room, TimeOnly? start = null)
    {
        Assert.True((await SaveAsync(offer.Id, null, At(room, start))).Succeeded);
        var when = start ?? Ten;
        return await db.Slots.SingleAsync(s => s.OfferId == offer.Id && s.StartTime == when);
    }

    private static async Task<Reservation> ReserveAsync(AppDbContext db, Slot slot, string userId, int places = 2)
    {
        var reservation = Reservation.Create(userId, slot, new ReservationDetails(ReservationKind.Private, places), TestData.Now);
        db.Reservations.Add(reservation);
        slot.RecountPlaces(slot.ReservedPlaces + places);
        await db.SaveChangesAsync();
        return reservation;
    }

    private static async Task<EducationPath> PathAsync(AppDbContext db, MainEvent mainEvent, params Slot[] slots)
    {
        var details = new PathDetails(
            "Ścieżka", null, null, null, TestData.FirstDay, null, null, PathMode.Exclusive, null, ReservationKinds.All);
        var path = EducationPath.Create(mainEvent, details, [.. slots.Select(s => PathTerm.From(s, mainEvent.Id))]);
        path.Publish();
        db.Paths.Add(path);
        await db.SaveChangesAsync();
        return path;
    }

    [LocalDbFact]
    public async Task LastActiveTermStaysWhileCancelledOneIsInActivePath()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, _) = await OfferAsync(db, mainEvent, repetitions: 2);
        var inPath = await PlannedAsync(db, offer, await RoomAsync(db));
        var last = await PlannedAsync(db, offer, await RoomAsync(db), Noon);
        var path = await PathAsync(db, mainEvent, inPath);
        Assert.True((await CancelAsync(offer.Id, inPath.Id)).Succeeded);

        var blocked = await RemoveAsync(offer.Id, last.Id);

        Assert.Equal(DomainErrors.OfferInActivePath, blocked.Error);
        await using (var check = await DbAsync())
        {
            Assert.Equal(OfferStatus.Scheduled, (await check.Offers.SingleAsync(o => o.Id == offer.Id)).Status);
            Assert.True(await check.Slots.AnyAsync(s => s.Id == last.Id));
            (await check.Paths.Include(p => p.Slots).SingleAsync(p => p.Id == path.Id)).Cancel(null);
            await check.SaveChangesAsync();
        }

        Assert.True((await RemoveAsync(offer.Id, last.Id)).Succeeded);
        await using var after = await DbAsync();
        Assert.Equal(OfferStatus.Accepted, (await after.Offers.SingleAsync(o => o.Id == offer.Id)).Status);
    }

    private static Task<List<string>> SubjectsAsync(AppDbContext db, string email) =>
        db.OutgoingEmails.AsNoTracking().Where(e => e.To == email).Select(e => e.Subject).ToListAsync();

    [LocalDbFact]
    public async Task MoveWithReservationsNeedsConfirmationThenKeepsThemAndNotifies()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, _) = await OfferAsync(db, mainEvent);
        var room = await RoomAsync(db);
        var slot = await PlannedAsync(db, offer, room);
        var (userId, email) = await UserAsync(db);
        var reservation = await ReserveAsync(db, slot, userId);
        reservation.MarkReminded(TestData.Now);
        await db.SaveChangesAsync();

        var asked = await SaveAsync(offer.Id, slot.Id, At(room, Noon, day: 1));
        var moved = await SaveAsync(offer.Id, slot.Id, At(room, Noon, day: 1), new SlotSaveOptions(ConfirmMove: true, Message: "Awaria sali."));

        Assert.Equal((AppErrors.MoveNeedsConfirmation, 1, 2), (asked.Error, asked.Affected, asked.AffectedPlaces));
        Assert.True(moved.Succeeded);
        var saved = await db.Reservations.AsNoTracking().SingleAsync(r => r.Id == reservation.Id);
        Assert.Equal(ReservationStatus.Confirmed, saved.Status);
        Assert.Null(saved.ReminderSentAt);
        Assert.StartsWith(EmailKinds.TermMoved, Assert.Single(await SubjectsAsync(db, email)), StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task TooLongMoveMessageIsRejected()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, _) = await OfferAsync(db, mainEvent);
        var room = await RoomAsync(db);
        var slot = await PlannedAsync(db, offer, room);

        var result = await SaveAsync(
            offer.Id, slot.Id, At(room, Noon), new SlotSaveOptions(ConfirmMove: true, Message: new string('x', Slot.CancellationMessageMaxLength + 1)));

        Assert.Equal(DomainErrors.TextTooLong, result.Error);
    }

    [LocalDbFact]
    public async Task MoveCannotBreakAPath()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (first, _) = await OfferAsync(db, mainEvent);
        var (second, _) = await OfferAsync(db, mainEvent);
        var firstSlot = await PlannedAsync(db, first, await RoomAsync(db));
        var secondRoom = await RoomAsync(db);
        var secondSlot = await PlannedAsync(db, second, secondRoom, Noon);
        await PathAsync(db, mainEvent, firstSlot, secondSlot);

        var overlap = await SaveAsync(second.Id, secondSlot.Id, At(secondRoom, new TimeOnly(11, 0)));
        var otherDay = await SaveAsync(second.Id, secondSlot.Id, At(secondRoom, Noon, day: 1));
        var later = await SaveAsync(second.Id, secondSlot.Id, At(secondRoom, new TimeOnly(14, 0)));

        Assert.Equal(AppErrors.SlotBreaksPath, overlap.Error);
        Assert.Equal(AppErrors.SlotBreaksPath, otherDay.Error);
        Assert.True(later.Succeeded);
    }

    [LocalDbFact]
    public async Task CancellingEndsDirectReservationsKeepsPathOnesAndFreesTheRoom()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, authorEmail) = await OfferAsync(db, mainEvent);
        var room = await RoomAsync(db);
        var slot = await PlannedAsync(db, offer, room);
        var path = await PathAsync(db, mainEvent, slot);
        var (directId, directEmail) = await UserAsync(db);
        var (pathId, pathEmail) = await UserAsync(db);
        var direct = await ReserveAsync(db, slot, directId);
        var inPath = Reservation.Create(pathId, path, new ReservationDetails(ReservationKind.Private, 3), TestData.Now);
        db.Reservations.Add(inPath);
        await db.SaveChangesAsync();

        Assert.True((await CancelAsync(offer.Id, slot.Id, "Prowadzący zachorował.")).Succeeded);

        Assert.Equal(ReservationStatus.CancelledByOrganizer, (await db.Reservations.AsNoTracking().SingleAsync(r => r.Id == direct.Id)).Status);
        Assert.Equal(ReservationStatus.Confirmed, (await db.Reservations.AsNoTracking().SingleAsync(r => r.Id == inPath.Id)).Status);
        var saved = await db.Slots.AsNoTracking().SingleAsync(s => s.Id == slot.Id);
        Assert.Equal((SlotStatus.Cancelled, 0), (saved.Status, saved.ReservedPlaces));
        Assert.StartsWith(EmailKinds.ReservationCancelledByOrganizer, Assert.Single(await SubjectsAsync(db, directEmail)), StringComparison.Ordinal);
        Assert.StartsWith(EmailKinds.PathTermCancelled, Assert.Single(await SubjectsAsync(db, pathEmail)), StringComparison.Ordinal);
        Assert.Contains(await SubjectsAsync(db, authorEmail), s => s.StartsWith(EmailKinds.OfferTermsChanged, StringComparison.Ordinal));

        var (other, _) = await OfferAsync(db, mainEvent);
        Assert.True((await SaveAsync(other.Id, null, At(room))).Succeeded);
    }

    [LocalDbFact]
    public async Task RestoredSlotCountsOnlyPathPlaces()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, _) = await OfferAsync(db, mainEvent);
        var slot = await PlannedAsync(db, offer, await RoomAsync(db));
        var path = await PathAsync(db, mainEvent, slot);
        var (directId, _) = await UserAsync(db);
        await ReserveAsync(db, slot, directId);
        db.Reservations.Add(Reservation.Create(directId, path, new ReservationDetails(ReservationKind.Private, 3), TestData.Now));
        await db.SaveChangesAsync();
        await CancelAsync(offer.Id, slot.Id);

        Assert.True((await RestoreAsync(offer.Id, slot.Id)).Succeeded);

        var saved = await db.Slots.AsNoTracking().SingleAsync(s => s.Id == slot.Id);
        Assert.Equal((SlotStatus.Active, 3), (saved.Status, saved.ReservedPlaces));
    }

    [LocalDbFact]
    public async Task RestoreIsBlockedWhenRoomWasTaken()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, _) = await OfferAsync(db, mainEvent);
        var (other, _) = await OfferAsync(db, mainEvent);
        var room = await RoomAsync(db);
        var slot = await PlannedAsync(db, offer, room);
        await CancelAsync(offer.Id, slot.Id);
        await SaveAsync(other.Id, null, At(room));

        Assert.Equal(AppErrors.SlotConflict, (await RestoreAsync(offer.Id, slot.Id)).Error);
        Assert.True((await db.Slots.AsNoTracking().SingleAsync(s => s.Id == slot.Id)).IsCancelled);
    }

    [LocalDbFact]
    public async Task RestoreIsBlockedWhenItWouldOverlapInsideAPath()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (first, _) = await OfferAsync(db, mainEvent);
        var (second, _) = await OfferAsync(db, mainEvent);
        var firstSlot = await PlannedAsync(db, first, await RoomAsync(db));
        var secondRoom = await RoomAsync(db);
        var secondSlot = await PlannedAsync(db, second, secondRoom, Noon);
        await PathAsync(db, mainEvent, firstSlot, secondSlot);
        await CancelAsync(first.Id, firstSlot.Id);
        Assert.True((await SaveAsync(second.Id, secondSlot.Id, At(secondRoom, new TimeOnly(11, 0)))).Succeeded);

        Assert.Equal(AppErrors.SlotBreaksPath, (await RestoreAsync(first.Id, firstSlot.Id)).Error);
    }

    [LocalDbFact]
    public async Task RestoreIsRejectedWhenPathPlacesExceedTheLimit()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, _) = await OfferAsync(db, mainEvent);
        var room = await RoomAsync(db);
        Assert.True((await SaveAsync(offer.Id, null, At(room, capacity: 2))).Succeeded);
        var slot = await db.Slots.SingleAsync(s => s.OfferId == offer.Id);
        var path = await PathAsync(db, mainEvent, slot);
        await CancelAsync(offer.Id, slot.Id);
        var (userId, _) = await UserAsync(db);
        db.Reservations.Add(Reservation.Create(userId, path, new ReservationDetails(ReservationKind.Private, 3), TestData.Now));
        await db.SaveChangesAsync();

        Assert.Equal(DomainErrors.CapacityBelowReserved, (await RestoreAsync(offer.Id, slot.Id)).Error);
        Assert.True((await db.Slots.AsNoTracking().SingleAsync(s => s.Id == slot.Id)).IsCancelled);
    }

    [LocalDbFact]
    public async Task RestoreCompletingTheDeclaredSlotsSchedulesTheOffer()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, email) = await OfferAsync(db, mainEvent, repetitions: 2);
        var room = await RoomAsync(db);
        var slot = await PlannedAsync(db, offer, room);
        await CancelAsync(offer.Id, slot.Id);
        await SaveAsync(offer.Id, null, At(room, Noon));
        Assert.Equal(OfferStatus.Accepted, (await db.Offers.AsNoTracking().SingleAsync(o => o.Id == offer.Id)).Status);

        Assert.True((await RestoreAsync(offer.Id, slot.Id)).Succeeded);

        Assert.Equal(OfferStatus.Scheduled, (await db.Offers.AsNoTracking().SingleAsync(o => o.Id == offer.Id)).Status);
        Assert.StartsWith(EmailKinds.OfferScheduled, Assert.Single(await SubjectsAsync(db, email)), StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task RemovingLastActiveSlotReturnsOfferToPlanning()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, email) = await OfferAsync(db, mainEvent);
        var slot = await PlannedAsync(db, offer, await RoomAsync(db));

        Assert.True((await RemoveAsync(offer.Id, slot.Id)).Succeeded);

        Assert.False(await db.Slots.AnyAsync(s => s.Id == slot.Id));
        Assert.Equal(OfferStatus.Accepted, (await db.Offers.AsNoTracking().SingleAsync(o => o.Id == offer.Id)).Status);
        var subjects = await SubjectsAsync(db, email);
        Assert.Equal(2, subjects.Count);
        Assert.Contains(subjects, s => s.StartsWith(EmailKinds.OfferTermsChanged, StringComparison.Ordinal));
    }

    [LocalDbFact]
    public async Task CancelledSlotWithReservationsKeepsItsHistory()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, _) = await OfferAsync(db, mainEvent);
        var slot = await PlannedAsync(db, offer, await RoomAsync(db));
        var (userId, _) = await UserAsync(db);
        var reservation = await ReserveAsync(db, slot, userId);

        Assert.True((await CancelAsync(offer.Id, slot.Id, "Awaria sali.")).Succeeded);
        var plan = await AsAdminAsync(s => s.GetRequiredService<GetSchedulePlan>().ExecuteAsync(offer.Id, false));
        var removed = await RemoveAsync(offer.Id, slot.Id);

        Assert.False(Assert.Single(plan!.Slots, s => s.Id == slot.Id).CanRemove);
        Assert.Equal(DomainErrors.SlotHasHistory, removed.Error);
        Assert.True(await db.Reservations.AnyAsync(r => r.Id == reservation.Id));
    }

    [LocalDbFact]
    public async Task SlotWithReservationsOrInPathCannotBeRemoved()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (reserved, _) = await OfferAsync(db, mainEvent);
        var (linked, _) = await OfferAsync(db, mainEvent);
        var reservedSlot = await PlannedAsync(db, reserved, await RoomAsync(db));
        var linkedSlot = await PlannedAsync(db, linked, await RoomAsync(db), Noon);
        var (userId, _) = await UserAsync(db);
        await ReserveAsync(db, reservedSlot, userId);
        await PathAsync(db, mainEvent, linkedSlot);

        Assert.Equal(DomainErrors.SlotHasReservations, (await RemoveAsync(reserved.Id, reservedSlot.Id)).Error);
        Assert.Equal(DomainErrors.SlotInPath, (await RemoveAsync(linked.Id, linkedSlot.Id)).Error);
    }

    [LocalDbFact]
    public async Task SlotOfAnotherOfferIsNotFound()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, _) = await OfferAsync(db, mainEvent);
        var (other, _) = await OfferAsync(db, mainEvent);
        var slot = await PlannedAsync(db, offer, await RoomAsync(db));

        Assert.Equal(AppErrors.NotFound, (await CancelAsync(other.Id, slot.Id)).Error);
        Assert.Equal(AppErrors.NotFound, (await RemoveAsync(other.Id, slot.Id)).Error);
        Assert.Equal(AppErrors.NotFound, (await RestoreAsync(other.Id, slot.Id)).Error);
    }
}