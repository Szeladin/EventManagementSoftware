using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Common;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Schedule;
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
public sealed class OfferScheduleLinkTests(DatabaseFixture fixture)
{
    private static readonly TimeOnly Ten = new(10, 0);
    private static readonly TimeOnly Noon = new(12, 0);

    private Task<AppDbContext> DbAsync() => fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    private async Task<T> RunAsync<T>(string? userId, Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin(userId);
        return await action(scope.ServiceProvider);
    }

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
        var user = TestUsers.Add(db, "Ewa", "Autorka", email);
        await db.SaveChangesAsync();
        return (user.Id, email);
    }

    private static async Task<(Offer Offer, string AuthorId)> OfferAsync(AppDbContext db, MainEvent mainEvent, int minutes = 60, int repetitions = 1)
    {
        var (authorId, _) = await UserAsync(db);
        var type = await db.ActivityTypes.SingleAsync(t => t.NamePl == "Warsztat");
        var content = new OfferContent(
            mainEvent.Id, type.Id, null, (await db.ScienceFields.OrderBy(x => x.Id).FirstAsync()).Id, (await db.TargetGroups.OrderBy(x => x.Id).FirstAsync()).Id,
            "Druk 3D", "Opis.", minutes, repetitions, 20, null, null);
        var offer = Offer.Create(
            authorId, content, type, [new OfferLeaderData(null, "Jan", "Kowal", $"{Guid.NewGuid():N}@example.com")], [], TestData.Now);
        offer.Submit(type, authorId, TestData.Now);
        offer.Decide(OfferDecision.Accept, null, "coordinator-1", TestData.Now);
        db.Offers.Add(offer);
        await db.SaveChangesAsync();
        return (offer, authorId);
    }

    private async Task<Slot> PlanAsync(AppDbContext db, Offer offer, int room, TimeOnly? start = null)
    {
        var at = start ?? Ten;
        var saved = await RunAsync(null, s => s.GetRequiredService<SavePlanSlot>().ExecuteAsync(
            offer.Id, null, new SlotInput(TestData.FirstDay, at, null, room, null), new SlotSaveOptions()));
        Assert.True(saved.Succeeded);
        return await db.Slots.SingleAsync(s => s.OfferId == offer.Id && s.StartTime == at);
    }

    private async Task ProposeAsync(int offerId, string authorId, Func<OfferDetails, OfferInput> change)
    {
        var mine = (await RunAsync(authorId, s => s.GetRequiredService<GetMyOffer>().ExecuteAsync(offerId)))!.Offer;
        var result = await RunAsync(authorId, s => s.GetRequiredService<ReviseOffer>().ExecuteAsync(change(mine)));
        Assert.True(result.Succeeded);
    }

    private Task ProposeDurationAsync(int offerId, string authorId, int minutes) => ProposeAsync(offerId, authorId, mine => new OfferInput(
        offerId, mine.RowVersion, mine.Content with { DurationMinutes = minutes }, mine.Leaders, mine.Equipment));

    private async Task<OfferChangeDecision> AcceptAsync(int offerId)
    {
        var review = (await RunAsync(null, s => s.GetRequiredService<GetOfferForReview>().ExecuteAsync(offerId)))!;
        return await RunAsync(null, s => s.GetRequiredService<DecideOfferChange>().ExecuteAsync(
            new ChangeDecisionInput(offerId, review.Review.Offer.RowVersion, Accept: true, null)));
    }

    private static async Task<EducationPath> PathAsync(AppDbContext db, MainEvent mainEvent, bool publish, params Slot[] slots)
    {
        var details = new PathDetails(
            "Ścieżka", null, null, null, TestData.FirstDay, null, null, PathMode.Exclusive, null, ReservationKinds.All);
        var path = EducationPath.Create(mainEvent, details, [.. slots.Select(s => PathTerm.From(s, mainEvent.Id))]);
        if (publish)
        {
            path.Publish();
        }

        db.Paths.Add(path);
        await db.SaveChangesAsync();
        return path;
    }

    [LocalDbFact]
    public async Task NewDurationMovesTermEndAndNotifiesReservations()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, authorId) = await OfferAsync(db, mainEvent);
        var slot = await PlanAsync(db, offer, await RoomAsync(db));
        var (userId, email) = await UserAsync(db);
        db.Reservations.Add(Reservation.Create(userId, slot, new ReservationDetails(ReservationKind.Private, 2), TestData.Now));
        slot.RecountPlaces(2);
        await db.SaveChangesAsync();
        await ProposeDurationAsync(offer.Id, authorId, 90);

        var review = (await RunAsync(null, s => s.GetRequiredService<GetOfferForReview>().ExecuteAsync(offer.Id, recordRead: false)))!;
        var decision = await AcceptAsync(offer.Id);

        Assert.Equal(new OfferChangeImpact(1, 1, 1, 0), review.Review.ChangeImpact);
        Assert.True(decision.Succeeded);
        var saved = await db.Slots.AsNoTracking().SingleAsync(s => s.Id == slot.Id);
        Assert.Equal((Ten, new TimeOnly(11, 30), 20), (saved.StartTime, saved.EndTime, saved.Capacity));
        var message = await db.OutgoingEmails.AsNoTracking().SingleAsync(e => e.To == email);
        Assert.StartsWith(EmailKinds.TermMoved, message.Subject, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task NewDurationLeavesTermsFromPastDays()
    {
        await using var db = await DbAsync();
        var past = TestClock.Today.AddDays(-1);
        var edition = Edition.Create("Trwająca " + Guid.NewGuid().ToString("N")[..8], null, null, null, past, TestClock.Today.AddDays(5));
        var mainEvent = edition.AddMainEvent("Piknik", null, null, null, past, TestClock.Today.AddDays(5));
        db.Editions.Add(edition);
        await db.SaveChangesAsync();
        var (offer, authorId) = await OfferAsync(db, mainEvent, repetitions: 2);
        var room = await RoomAsync(db);
        var held = Slot.Plan(offer, mainEvent, new SlotTerm(past, Ten, null, room, 20));
        var today = Slot.Plan(offer, mainEvent, new SlotTerm(TestClock.Today, Ten, null, room, 20));
        db.Slots.AddRange(held, today);
        await db.SaveChangesAsync();
        offer.FinishPlanning(2, "coordinator-1", TestData.Now);
        var (userId, email) = await UserAsync(db);
        db.Reservations.Add(Reservation.Create(userId, held, new ReservationDetails(ReservationKind.Private, 2), TestData.Now));
        held.RecountPlaces(2);
        await db.SaveChangesAsync();
        await ProposeDurationAsync(offer.Id, authorId, 90);

        var review = (await RunAsync(null, s => s.GetRequiredService<GetOfferForReview>().ExecuteAsync(offer.Id, recordRead: false)))!;
        Assert.True((await AcceptAsync(offer.Id)).Succeeded);

        Assert.Equal(new OfferChangeImpact(2, 1, 0, 0), review.Review.ChangeImpact);
        Assert.Equal(new TimeOnly(11, 0), (await db.Slots.AsNoTracking().SingleAsync(s => s.Id == held.Id)).EndTime);
        Assert.Equal(new TimeOnly(11, 30), (await db.Slots.AsNoTracking().SingleAsync(s => s.Id == today.Id)).EndTime);
        Assert.False(await db.OutgoingEmails.AnyAsync(e => e.To == email));
    }

    [LocalDbFact]
    public async Task ChangeThatCollidesInTheRoomIsBlockedAndLeavesEverything()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, authorId) = await OfferAsync(db, mainEvent);
        var (other, _) = await OfferAsync(db, mainEvent);
        var room = await RoomAsync(db);
        var slot = await PlanAsync(db, offer, room);
        await PlanAsync(db, other, room, new TimeOnly(11, 0));
        await ProposeDurationAsync(offer.Id, authorId, 90);

        var decision = await AcceptAsync(offer.Id);

        Assert.Equal(AppErrors.ChangeBlocked, decision.Error);
        var block = Assert.Single(decision.Blocks);
        Assert.Equal((ChangeBlockKind.Location, "Druk 3D"), (block.Kind, block.OtherTitle));
        Assert.Equal(new TimeOnly(11, 0), (await db.Slots.AsNoTracking().SingleAsync(s => s.Id == slot.Id)).EndTime);
        Assert.Equal(60, (await db.Offers.AsNoTracking().SingleAsync(o => o.Id == offer.Id)).DurationMinutes);
        Assert.True(await db.OfferChangeRequests.AnyAsync(r => r.OfferId == offer.Id && r.Status == OfferChangeStatus.Pending));
    }

    [LocalDbFact]
    public async Task NewLeaderBusyAtThatTimeBlocksTheChange()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, authorId) = await OfferAsync(db, mainEvent);
        var (other, _) = await OfferAsync(db, mainEvent);
        await PlanAsync(db, offer, await RoomAsync(db));
        await PlanAsync(db, other, await RoomAsync(db));
        var busy = await db.Set<OfferLeader>().AsNoTracking().OrderBy(l => l.Id).FirstAsync(l => l.OfferId == other.Id);
        await ProposeAsync(offer.Id, authorId, mine => new OfferInput(
            offer.Id, mine.RowVersion, mine.Content, [new OfferLeaderData(null, "Inny", "Prowadzący", busy.Email)], mine.Equipment));

        var decision = await AcceptAsync(offer.Id);

        Assert.Equal(AppErrors.ChangeBlocked, decision.Error);
        Assert.Equal(ChangeBlockKind.Leader, Assert.Single(decision.Blocks).Kind);
    }

    [LocalDbFact]
    public async Task DurationPastMidnightIsBlocked()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, authorId) = await OfferAsync(db, mainEvent);
        await PlanAsync(db, offer, await RoomAsync(db), new TimeOnly(22, 30));
        await ProposeDurationAsync(offer.Id, authorId, 120);

        var decision = await AcceptAsync(offer.Id);

        Assert.Equal(ChangeBlockKind.TimeRange, Assert.Single(decision.Blocks).Kind);
    }

    [LocalDbFact]
    public async Task DurationBreakingAPathIsBlocked()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, authorId) = await OfferAsync(db, mainEvent);
        var (other, _) = await OfferAsync(db, mainEvent);
        var first = await PlanAsync(db, offer, await RoomAsync(db));
        var second = await PlanAsync(db, other, await RoomAsync(db), new TimeOnly(11, 0));
        await PathAsync(db, mainEvent, publish: false, first, second);
        await ProposeDurationAsync(offer.Id, authorId, 90);

        var decision = await AcceptAsync(offer.Id);

        Assert.Equal((ChangeBlockKind.Path, "Ścieżka"), (Assert.Single(decision.Blocks).Kind, decision.Blocks[0].OtherTitle));
    }

    [LocalDbFact]
    public async Task LimitChangeKeepsPlannedLimitAndWarnsAboutFullTerms()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, authorId) = await OfferAsync(db, mainEvent);
        var slot = await PlanAsync(db, offer, await RoomAsync(db));
        slot.RecountPlaces(10);
        await db.SaveChangesAsync();
        await ProposeAsync(offer.Id, authorId, mine => new OfferInput(
            offer.Id, mine.RowVersion, mine.Content with { MaxParticipants = 5 }, mine.Leaders, mine.Equipment));

        var review = (await RunAsync(null, s => s.GetRequiredService<GetOfferForReview>().ExecuteAsync(offer.Id, recordRead: false)))!;
        var decision = await AcceptAsync(offer.Id);

        Assert.Equal(new OfferChangeImpact(1, 0, 0, 1), review.Review.ChangeImpact);
        Assert.True(decision.Succeeded);
        Assert.Equal(20, (await db.Slots.AsNoTracking().SingleAsync(s => s.Id == slot.Id)).Capacity);
    }

    [LocalDbFact]
    public async Task RestoredTermUsesTheCurrentDuration()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, authorId) = await OfferAsync(db, mainEvent);
        var slot = await PlanAsync(db, offer, await RoomAsync(db));
        await RunAsync(null, s => s.GetRequiredService<CancelPlanSlot>().ExecuteAsync(offer.Id, slot.Id, null));
        await ProposeDurationAsync(offer.Id, authorId, 90);
        Assert.True((await AcceptAsync(offer.Id)).Succeeded);

        var restored = await RunAsync(null, s => s.GetRequiredService<RestorePlanSlot>().ExecuteAsync(offer.Id, slot.Id));

        Assert.True(restored.Succeeded);
        Assert.Equal(new TimeOnly(11, 30), (await db.Slots.AsNoTracking().SingleAsync(s => s.Id == slot.Id)).EndTime);
    }

    [LocalDbFact]
    public async Task WithdrawalRemovesTermsAndDraftPathLinks()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, authorId) = await OfferAsync(db, mainEvent);
        var slot = await PlanAsync(db, offer, await RoomAsync(db));
        var path = await PathAsync(db, mainEvent, publish: false, slot);

        var result = await RunAsync(authorId, s => s.GetRequiredService<CancelOffer>().ExecuteAsync(offer.Id));

        Assert.True(result.Succeeded);
        Assert.Equal(OfferStatus.Cancelled, (await db.Offers.AsNoTracking().SingleAsync(o => o.Id == offer.Id)).Status);
        Assert.False(await db.Slots.AnyAsync(s => s.Id == slot.Id));
        Assert.False(await db.Set<PathSlot>().AnyAsync(l => l.PathId == path.Id));
    }

    [LocalDbFact]
    public async Task WithdrawalKeepsTermsWithReservationHistoryAsCancelled()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, authorId) = await OfferAsync(db, mainEvent, repetitions: 3);
        var room = await RoomAsync(db);
        var cancelled = await PlanAsync(db, offer, room, Ten);
        var active = await PlanAsync(db, offer, room, Noon);
        var empty = await PlanAsync(db, offer, room, new TimeOnly(14, 0));
        var two = new ReservationDetails(ReservationKind.Private, 2);
        var byOrganizer = Reservation.Create(authorId, cancelled, two, TestData.Now);
        var byUser = Reservation.Create(authorId, active, two, TestData.Now);
        byOrganizer.Cancel(byOrganizer: true, "Odwołane.", TestData.Now);
        byUser.Cancel(byOrganizer: false, null, TestData.Now);
        db.Reservations.AddRange(byOrganizer, byUser);
        cancelled.Cancel("Prowadzący zachorował.");
        await db.SaveChangesAsync();

        var result = await RunAsync(authorId, s => s.GetRequiredService<CancelOffer>().ExecuteAsync(offer.Id));

        Assert.True(result.Succeeded);
        Assert.Equal(2, await db.Reservations.CountAsync(r => r.Id == byOrganizer.Id || r.Id == byUser.Id));
        var kept = await db.Slots.AsNoTracking().Where(s => s.OfferId == offer.Id).OrderBy(s => s.StartTime).ToListAsync();
        Assert.Equal([cancelled.Id, active.Id], kept.Select(s => s.Id));
        Assert.All(kept, s => Assert.True(s.IsCancelled));
        Assert.DoesNotContain(kept, s => s.Id == empty.Id);
        Assert.Equal(OfferStatus.Cancelled, (await db.Offers.AsNoTracking().SingleAsync(o => o.Id == offer.Id)).Status);
    }

    [LocalDbFact]
    public async Task OfferWithReservationsCannotBeWithdrawn()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, authorId) = await OfferAsync(db, mainEvent);
        var slot = await PlanAsync(db, offer, await RoomAsync(db));
        slot.RecountPlaces(2);
        await db.SaveChangesAsync();

        var result = await RunAsync(authorId, s => s.GetRequiredService<CancelOffer>().ExecuteAsync(offer.Id));

        Assert.Equal(AppErrors.OfferHasReservations, result.Error);
        Assert.Equal(OfferStatus.Scheduled, (await db.Offers.AsNoTracking().SingleAsync(o => o.Id == offer.Id)).Status);
    }

    [LocalDbFact]
    public async Task OfferInPublishedPathCannotBeWithdrawn()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, authorId) = await OfferAsync(db, mainEvent);
        var slot = await PlanAsync(db, offer, await RoomAsync(db));
        await PathAsync(db, mainEvent, publish: true, slot);

        var result = await RunAsync(authorId, s => s.GetRequiredService<CancelOffer>().ExecuteAsync(offer.Id));

        Assert.Equal(AppErrors.OfferInPath, result.Error);
        Assert.True(await db.Slots.AnyAsync(s => s.Id == slot.Id));
    }

    [LocalDbFact]
    public async Task AuthorSeesTermsOnlyAfterScheduling()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, authorId) = await OfferAsync(db, mainEvent, repetitions: 2);
        var room = await RoomAsync(db);
        var slot = await PlanAsync(db, offer, room);
        var before = (await RunAsync(authorId, s => s.GetRequiredService<GetMyOffer>().ExecuteAsync(offer.Id)))!;
        await PlanAsync(db, offer, room, Noon);

        var after = (await RunAsync(authorId, s => s.GetRequiredService<GetMyOffer>().ExecuteAsync(offer.Id)))!;

        Assert.Empty(before.Offer.Terms);
        Assert.Equal(2, after.Offer.Terms.Count);
        var term = after.Offer.Terms[0];
        Assert.Equal((slot.Date, slot.StartTime, false), (term.Date, term.StartTime, term.IsCancelled));
        Assert.Contains(", ", term.Place, StringComparison.Ordinal);
    }
}