using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Common;
using UbbEvents.Application.Editions;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Locations;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Schedule;
using UbbEvents.Domain.Registrations;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Editions;

[Collection(DatabaseCollection.Name)]
public sealed class EditionUseCaseTests(DatabaseFixture fixture)
{
    private static string Unique(string name) => $"{name} {Guid.NewGuid().ToString("N")[..6]}";

    private static EditionInput Input(int? id, string name, string? version = null) =>
        new(id, name, null, null, null, TestData.FirstDay, TestData.LastDay, version);

    private async Task<T> RunAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        return await action(scope.ServiceProvider);
    }

    private Task<Result<int>> SaveAsync(EditionInput input) => RunAsync(s => s.GetRequiredService<SaveEdition>().ExecuteAsync(input));

    private Task<EditionDetails?> GetAsync(int id) => RunAsync(s => s.GetRequiredService<GetEdition>().ExecuteAsync(id));

    private Task<Result> DeleteAsync(int id) => RunAsync(s => s.GetRequiredService<DeleteEdition>().ExecuteAsync(id));

    private Task<AppDbContext> DbAsync() => fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    [LocalDbFact]
    public async Task SavedEditionIsListedAndReadWithVersion()
    {
        var name = Unique("Festiwal");

        var id = (await SaveAsync(Input(null, $" {name} "))).Value;

        var details = (await GetAsync(id))!;
        Assert.Equal((name, EditionStatus.Draft, TestData.FirstDay), (details.NamePl, details.Status, details.StartDate));
        Assert.NotEmpty(details.RowVersion);
        var listed = Assert.Single(await RunAsync(s => s.GetRequiredService<ListEditions>().ExecuteAsync()), e => e.Id == id);
        Assert.Equal((name, EditionStatus.Draft), (listed.NamePl, listed.Status));
    }

    [LocalDbFact]
    public async Task OldVersionIsRejectedAfterAnotherSave()
    {
        var id = (await SaveAsync(Input(null, Unique("Festiwal")))).Value;
        var opened = (await GetAsync(id))!.RowVersion;

        Assert.True((await SaveAsync(Input(id, "Pierwsza osoba", opened))).Succeeded);
        var second = await SaveAsync(Input(id, "Druga osoba", opened));

        Assert.Equal(AppErrors.Concurrency, second.Error);
        Assert.Equal("Pierwsza osoba", (await GetAsync(id))!.NamePl);
    }

    [LocalDbFact]
    public async Task PublishedEditionShowsStatusAndWindowState()
    {
        await using var db = await DbAsync();
        var (edition, _) = await TestData.EditionAsync(db);
        edition.SetTimeWindow(TimeWindowKind.Registration, TestData.FirstDay.AddDays(-30), TestData.LastDay.AddDays(1));
        await db.SaveChangesAsync();

        Assert.True((await RunAsync(s => s.GetRequiredService<SetEditionPublished>().ExecuteAsync(edition.Id, true))).Succeeded);

        var details = (await GetAsync(edition.Id))!;
        Assert.Equal(EditionStatus.Published, details.Status);
        var window = Assert.Single(details.Windows);
        Assert.Equal((TimeWindowKind.Registration, TimeWindowState.Scheduled), (window.Kind, window.State));
        Assert.Equal([TimeWindowWarning.RegistrationEndsAfterEdition], details.Warnings);
    }

    [LocalDbFact]
    public async Task DeletingDraftRemovesEverythingThatBelongsToIt()
    {
        int editionId, mainEventId;
        await using (var db = await DbAsync())
        {
            var (edition, mainEvent) = await TestData.EditionAsync(db);
            edition.SetTimeWindow(TimeWindowKind.OfferSubmission, TestData.FirstDay.AddDays(-60), TestData.FirstDay.AddDays(-30));
            db.Locations.Add(Location.CreateTemporary(edition.Id, "Namiot", 40));
            var userId = await TestData.AdminIdAsync(db);
            var unit = DictionaryEntry.Create(DictionaryKind.Unit, Unique("Wydział"), null, 10);
            db.Add(unit);
            await db.SaveChangesAsync();
            db.CoordinatorScopes.AddRange(
                CoordinatorScope.ForUnit(userId, edition.Id, unit.Id), CoordinatorScope.ForMainEvent(userId, mainEvent.Id));
            await db.SaveChangesAsync();
            (editionId, mainEventId) = (edition.Id, mainEvent.Id);
        }

        Assert.True((await DeleteAsync(editionId)).Succeeded);

        await using var check = await DbAsync();
        Assert.False(await check.Editions.AnyAsync(e => e.Id == editionId));
        Assert.False(await check.Set<MainEvent>().AnyAsync(m => m.EditionId == editionId));
        Assert.False(await check.Set<TimeWindow>().AnyAsync(w => w.EditionId == editionId));
        Assert.False(await check.Locations.AnyAsync(l => l.EditionId == editionId));
        Assert.False(await check.CoordinatorScopes.AnyAsync(s => s.EditionId == editionId || s.MainEventId == mainEventId));
    }

    [LocalDbFact]
    public async Task DraftWithOffersIsKept()
    {
        int editionId;
        await using (var db = await DbAsync())
        {
            var (edition, mainEvent) = await TestData.EditionAsync(db);
            await TestData.AcceptedOfferAsync(db, mainEvent);
            editionId = edition.Id;
        }

        var result = await DeleteAsync(editionId);

        Assert.Equal(AppErrors.EditionHasActiveOffers, result.Error);
        await using var check = await DbAsync();
        Assert.True(await check.Editions.AnyAsync(e => e.Id == editionId));
    }

    private static async Task<Offer> OfferAsync(AppDbContext db, MainEvent mainEvent, bool submit, int? roomId = null)
    {
        var author = TestUsers.Add(db, "Ewa", "Autorka");
        var type = await db.ActivityTypes.SingleAsync(t => t.NamePl == "Warsztat");
        var field = await db.ScienceFields.OrderBy(x => x.Id).FirstAsync();
        var group = await db.TargetGroups.OrderBy(x => x.Id).FirstAsync();
        var equipment = await db.EquipmentTypes.OrderBy(x => x.Id).FirstAsync();
        var content = new OfferContent(mainEvent.Id, type.Id, null, field.Id, group.Id, "Druk 3D", "Opis.", 90, 1, 20, roomId, null);
        var offer = Offer.Create(
            author.Id, content, type, [new OfferLeaderData(null, "Jan", "Kowal", "jan@example.com")], [new OfferEquipmentData(equipment.Id, 1)],
            TestData.Now);
        if (submit)
        {
            offer.Submit(type, author.Id, TestData.Now);
            offer.AddComment(author.Id, "Komentarz", TestData.Now);
        }

        db.Offers.Add(offer);
        await db.SaveChangesAsync();
        return offer;
    }

    [LocalDbFact]
    public async Task HiddenEditionWithDraftsAndClosedOffersIsRemovedWithEverything()
    {
        await using var db = await DbAsync();
        var (edition, mainEvent) = await TestData.EditionAsync(db);
        var (other, otherEvent) = await TestData.EditionAsync(db);
        var tent = Location.CreateTemporary(edition.Id, "Namiot", 40);
        db.Locations.Add(tent);
        await db.SaveChangesAsync();
        var draft = await OfferAsync(db, mainEvent, submit: false, tent.Id);
        var rejected = await OfferAsync(db, mainEvent, submit: true);
        rejected.Decide(OfferDecision.Reject, "Poza tematem.", "coordinator-1", TestData.Now);
        var cancelled = await OfferAsync(db, mainEvent, submit: true);
        cancelled.Decide(OfferDecision.Accept, null, "coordinator-1", TestData.Now);
        var kept = await OfferAsync(db, otherEvent, submit: false);
        var slot = Slot.Plan(cancelled, mainEvent, new SlotTerm(TestData.FirstDay, new TimeOnly(10, 0), null, tent.Id, 20));
        db.Slots.Add(slot);
        await db.SaveChangesAsync();
        db.Paths.Add(EducationPath.Create(
            mainEvent,
            new PathDetails("Ścieżka", null, null, null, TestData.FirstDay, null, null, PathMode.Exclusive, null, ReservationKinds.All),
            [PathTerm.From(slot, mainEvent.Id)]));
        slot.Cancel(null);
        cancelled.CancelByOrganizer("Rezygnacja.", "coordinator-1", TestData.Now);
        await db.SaveChangesAsync();

        var contents = await RunAsync(s => s.GetRequiredService<GetEditionContents>().ExecuteAsync(edition.Id));
        var withoutName = await DeleteAsync(edition.Id);
        var result = await RunAsync(s => s.GetRequiredService<DeleteEdition>().ExecuteAsync(edition.Id, edition.NamePl));

        Assert.Equal(new EditionContents(1, 2, 0, 0), contents);
        Assert.Equal(AppErrors.EditionNameMismatch, withoutName.Error);
        Assert.True(result.Succeeded);
        await using var check = await DbAsync();
        int[] ids = [draft.Id, rejected.Id, cancelled.Id];
        Assert.False(await check.Editions.AnyAsync(e => e.Id == edition.Id));
        Assert.False(await check.Offers.AnyAsync(o => ids.Contains(o.Id)));
        Assert.False(await check.Set<OfferComment>().AnyAsync(c => ids.Contains(c.OfferId)));
        Assert.False(await check.Slots.AnyAsync(s => ids.Contains(s.OfferId)));
        Assert.False(await check.Paths.AnyAsync(p => p.MainEventId == mainEvent.Id));
        Assert.False(await check.Locations.AnyAsync(l => l.Id == tent.Id));
        Assert.True(await check.Offers.AnyAsync(o => o.Id == kept.Id));
        Assert.True(await check.Editions.AnyAsync(e => e.Id == other.Id));
    }

    [LocalDbFact]
    public async Task EveryReservationAndQueueEntryEverMadeKeepsTheEdition()
    {
        await using var db = await DbAsync();
        var (edition, mainEvent) = await TestData.EditionAsync(db);
        var offer = await OfferAsync(db, mainEvent, submit: true);
        offer.Decide(OfferDecision.Accept, null, "coordinator-1", TestData.Now);
        var slot = await TestData.SlotAsync(db, offer, mainEvent, 10);
        var reservation = Reservation.Create(offer.AuthorId!, slot, new ReservationDetails(ReservationKind.Private, 2), TestData.Now);
        db.Reservations.Add(reservation);
        reservation.Cancel(byOrganizer: false, null, TestData.Now);
        offer.CancelByOrganizer("Rezygnacja.", "coordinator-1", TestData.Now);
        await db.SaveChangesAsync();

        Assert.Equal(new EditionContents(0, 1, 0, 1), await RunAsync(s => s.GetRequiredService<GetEditionContents>().ExecuteAsync(edition.Id)));
        Assert.Equal(
            AppErrors.EditionHadReservations,
            (await RunAsync(s => s.GetRequiredService<DeleteEdition>().ExecuteAsync(edition.Id, edition.NamePl))).Error);

        db.Reservations.Remove(reservation);
        await db.SaveChangesAsync();
        db.WaitlistEntries.Add(WaitlistEntry.Create(offer.AuthorId!, slot, new ReservationDetails(ReservationKind.Private, 2), TestData.Now));
        await db.SaveChangesAsync();
        Assert.Equal(1, (await RunAsync(s => s.GetRequiredService<GetEditionContents>().ExecuteAsync(edition.Id))).Reservations);
    }
}
