using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Common;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Reservations;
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

namespace UbbEvents.IntegrationTests.Offers;

[Collection(DatabaseCollection.Name)]
public sealed class OfferCancellationTests(DatabaseFixture fixture)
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

    private async Task<Result> CancelAsync(int offerId, string? reason = "Prowadzący zrezygnował.", string? message = null, string? version = null)
    {
        var review = (await RunAsync(null, s => s.GetRequiredService<GetOfferForReview>().ExecuteAsync(offerId)))!;
        return await RunAsync(null, s => s.GetRequiredService<CancelAcceptedOffer>().ExecuteAsync(
            new OfferCancelInput(offerId, version ?? review.Review.Offer.RowVersion, reason, message)));
    }

    private Task<OfferCancelPreview?> PreviewAsync(int offerId) =>
        RunAsync(null, s => s.GetRequiredService<GetOfferCancelPreview>().ExecuteAsync(offerId));

    private static Task<Offer> SavedAsync(AppDbContext db, int id) =>
        db.Offers.AsNoTracking().Include(o => o.History).SingleAsync(o => o.Id == id);

    [LocalDbFact]
    public async Task CancelledOfferStaysInTheReservationPanelWithItsPeople()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, _) = await OfferAsync(db, mainEvent);
        var slot = await PlanAsync(db, offer, await RoomAsync(db));
        var (userId, _) = await UserAsync(db);
        var reservation = Reservation.Create(userId, slot, new ReservationDetails(ReservationKind.Private, 2), TestData.Now);
        db.Reservations.Add(reservation);
        slot.RecountPlaces(2);
        await db.SaveChangesAsync();

        Assert.True((await CancelAsync(offer.Id)).Succeeded);

        var terms = await fixture.Services.GetRequiredService<IReservationQueries>().TermsAsync(mainEvent.Id);
        var export = await fixture.Services.GetRequiredService<IReservationExportQueries>().EventAsync(mainEvent.Id);
        Assert.True(Assert.Single(terms, t => t.SlotId == slot.Id).IsCancelled);
        var held = Assert.Single(export!.Terms, t => t.Term.SlotId == slot.Id);
        Assert.Equal(ReservationStatus.CancelledByOrganizer, Assert.Single(held.Reservations).Status);
    }

    [LocalDbFact]
    public async Task WaitingListOfCancelledOfferExpiresWithEmail()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, _) = await OfferAsync(db, mainEvent);
        var slot = await PlanAsync(db, offer, await RoomAsync(db));
        var (userId, _) = await UserAsync(db);
        var (waitingId, waitingEmail) = await UserAsync(db);
        db.Reservations.Add(Reservation.Create(userId, slot, new ReservationDetails(ReservationKind.Private, 2), TestData.Now));
        slot.RecountPlaces(2);
        var entry = WaitlistEntry.Create(waitingId, slot, new ReservationDetails(ReservationKind.Private, 2), TestData.Now);
        db.WaitlistEntries.Add(entry);
        await db.SaveChangesAsync();

        Assert.True((await CancelAsync(offer.Id)).Succeeded);
        await db.WaitlistEntries.Where(w => w.SlotId != slot.Id).ExecuteDeleteAsync();
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            using var system = TestActors.AsSystem();
            Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<ProcessWaitlist>().ExecuteAsync());
        }

        Assert.Equal(WaitlistStatus.Expired, (await db.WaitlistEntries.AsNoTracking().SingleAsync(w => w.Id == entry.Id)).Status);
        Assert.Contains(
            await db.OutgoingEmails.AsNoTracking().Where(e => e.To == waitingEmail).Select(e => e.Subject).ToListAsync(),
            subject => subject.StartsWith(EmailKinds.WaitlistExpired, StringComparison.Ordinal));
    }

    [LocalDbFact]
    public async Task CancellingNotifiesEveryoneAndKeepsHistory()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, authorId) = await OfferAsync(db, mainEvent, repetitions: 2);
        var room = await RoomAsync(db);
        var reserved = await PlanAsync(db, offer, room, Ten);
        var empty = await PlanAsync(db, offer, room, Noon);
        var (userId, email) = await UserAsync(db);
        var reservation = Reservation.Create(userId, reserved, new ReservationDetails(ReservationKind.Private, 2), TestData.Now);
        db.Reservations.Add(reservation);
        reserved.RecountPlaces(2);
        await db.SaveChangesAsync();

        var preview = await PreviewAsync(offer.Id);
        var result = await CancelAsync(offer.Id, " Prowadzący zrezygnował. ", "Zapraszamy na inne zajęcia.");

        Assert.Equal((2, 1), (preview!.Terms, preview.Reservations));
        Assert.Empty(preview.Paths);
        Assert.True(result.Succeeded);
        var saved = await SavedAsync(db, offer.Id);
        var entry = saved.History.OrderBy(h => h.Id).Last();
        Assert.Equal(
            (OfferStatus.Cancelled, OfferHistoryAction.CancelledByOrganizer, "Prowadzący zrezygnował."), (saved.Status, entry.Action, entry.Note));
        var slot = await db.Slots.AsNoTracking().SingleAsync(s => s.OfferId == offer.Id);
        Assert.Equal((reserved.Id, true, 0, "Zapraszamy na inne zajęcia."), (slot.Id, slot.IsCancelled, slot.ReservedPlaces, slot.CancellationMessage));
        Assert.False(await db.Slots.AnyAsync(s => s.Id == empty.Id));
        Assert.Equal(
            ReservationStatus.CancelledByOrganizer, (await db.Reservations.AsNoTracking().SingleAsync(r => r.Id == reservation.Id)).Status);
        var toParticipant = await db.OutgoingEmails.AsNoTracking().SingleAsync(e => e.To == email);
        Assert.StartsWith(EmailKinds.ReservationCancelledByOrganizer, toParticipant.Subject, StringComparison.Ordinal);
        Assert.DoesNotContain("zrezygnował", toParticipant.TextBody, StringComparison.Ordinal);
        var author = await db.Users.Where(u => u.Id == authorId).Select(u => u.Email).SingleAsync();
        Assert.Contains(
            await db.OutgoingEmails.AsNoTracking().Where(e => e.To == author).ToListAsync(),
            e => e.Subject.StartsWith(EmailKinds.OfferCancelled, StringComparison.Ordinal));
    }

    [LocalDbFact]
    public async Task AcceptedOfferWithoutTermsIsCancelledWithItsPendingChange()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, authorId) = await OfferAsync(db, mainEvent);
        var mine = (await RunAsync(authorId, s => s.GetRequiredService<GetMyOffer>().ExecuteAsync(offer.Id)))!.Offer;
        Assert.True((await RunAsync(authorId, s => s.GetRequiredService<ReviseOffer>().ExecuteAsync(new OfferInput(
            offer.Id, mine.RowVersion, mine.Content with { DurationMinutes = 90 }, mine.Leaders, mine.Equipment)))).Succeeded);

        Assert.True((await CancelAsync(offer.Id)).Succeeded);

        Assert.Equal(OfferStatus.Cancelled, (await SavedAsync(db, offer.Id)).Status);
        Assert.False(await db.OfferChangeRequests.AnyAsync(r => r.OfferId == offer.Id && r.Status == OfferChangeStatus.Pending));
        var review = (await RunAsync(null, s => s.GetRequiredService<GetOfferForReview>().ExecuteAsync(offer.Id)))!;
        Assert.False(review.CanCancel);
        Assert.Equal(DomainErrors.OfferNotCancellable, (await CancelAsync(offer.Id)).Error);
    }

    [LocalDbFact]
    public async Task ReasonAndCurrentVersionAreRequired()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, _) = await OfferAsync(db, mainEvent);
        var slot = await PlanAsync(db, offer, await RoomAsync(db));

        Assert.Equal(DomainErrors.CancelReasonRequired, (await CancelAsync(offer.Id, "  ")).Error);
        Assert.Equal(AppErrors.Concurrency, (await CancelAsync(offer.Id, version: Convert.ToBase64String(new byte[8]))).Error);

        Assert.Equal(OfferStatus.Scheduled, (await SavedAsync(db, offer.Id)).Status);
        Assert.False((await db.Slots.AsNoTracking().SingleAsync(s => s.Id == slot.Id)).IsCancelled);
    }

    [LocalDbFact]
    public async Task OfferInPublishedPathIsBlockedAndDraftPathIsNot()
    {
        await using var db = await DbAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (offer, _) = await OfferAsync(db, mainEvent);
        var slot = await PlanAsync(db, offer, await RoomAsync(db));
        var path = await PathAsync(db, mainEvent, publish: true, slot);

        Assert.Equal(["Ścieżka"], (await PreviewAsync(offer.Id))!.Paths);
        Assert.Equal(AppErrors.CancelledOfferInPath, (await CancelAsync(offer.Id)).Error);
        Assert.Equal(OfferStatus.Scheduled, (await SavedAsync(db, offer.Id)).Status);

        await db.Paths.Where(p => p.Id == path.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.IsPublished, false));
        Assert.Empty((await PreviewAsync(offer.Id))!.Paths);
        Assert.True((await CancelAsync(offer.Id)).Succeeded);
        Assert.False(await db.Set<PathSlot>().AnyAsync(l => l.PathId == path.Id));
    }

    [LocalDbFact]
    public async Task TermsThatStartedStayUntouched()
    {
        await using var db = await DbAsync();
        var today = TestClock.Today;
        var edition = Edition.Create("Trwająca " + Guid.NewGuid().ToString("N")[..8], null, null, null, today.AddDays(-1), today.AddDays(5));
        var mainEvent = edition.AddMainEvent("Piknik", null, null, null, today.AddDays(-1), today.AddDays(5));
        db.Editions.Add(edition);
        await db.SaveChangesAsync();
        var (offer, _) = await OfferAsync(db, mainEvent, repetitions: 2);
        var room = await RoomAsync(db);
        var held = Slot.Plan(offer, mainEvent, new SlotTerm(today.AddDays(-1), Ten, null, room, 20));
        var upcoming = Slot.Plan(offer, mainEvent, new SlotTerm(today.AddDays(1), Ten, null, room, 20));
        db.Slots.AddRange(held, upcoming);
        await db.SaveChangesAsync();
        offer.FinishPlanning(2, "coordinator-1", TestData.Now);
        var (userId, _) = await UserAsync(db);
        db.Reservations.Add(Reservation.Create(userId, held, new ReservationDetails(ReservationKind.Private, 2), TestData.Now));
        held.RecountPlaces(2);
        await db.SaveChangesAsync();

        Assert.Equal((1, 0), ((await PreviewAsync(offer.Id))!.Terms, (await PreviewAsync(offer.Id))!.Reservations));
        Assert.True((await CancelAsync(offer.Id)).Succeeded);

        var left = await db.Slots.AsNoTracking().SingleAsync(s => s.OfferId == offer.Id);
        Assert.Equal((held.Id, false, 2), (left.Id, left.IsCancelled, left.ReservedPlaces));
    }

    [LocalDbFact]
    public async Task OfferOfEndedEventIsNotCancelled()
    {
        await using var db = await DbAsync();
        var today = TestClock.Today;
        var edition = Edition.Create("Miniona " + Guid.NewGuid().ToString("N")[..8], null, null, null, today.AddDays(-5), today.AddDays(-1));
        var mainEvent = edition.AddMainEvent("Piknik", null, null, null, today.AddDays(-5), today.AddDays(-1));
        db.Editions.Add(edition);
        await db.SaveChangesAsync();
        var (offer, _) = await OfferAsync(db, mainEvent);

        var review = (await RunAsync(null, s => s.GetRequiredService<GetOfferForReview>().ExecuteAsync(offer.Id)))!;

        Assert.False(review.CanCancel);
        Assert.Equal(AppErrors.OfferEventEnded, (await CancelAsync(offer.Id)).Error);
    }
}
