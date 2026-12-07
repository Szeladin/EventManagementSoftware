using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Reservations;
using UbbEvents.Domain.Registrations;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Reservations;

[Collection(DatabaseCollection.Name)]
public sealed class ReservationExportQueriesTests(DatabaseFixture fixture)
{
    private static readonly ReservationDetails Two = new(ReservationKind.Private, 2);

    private IReservationExportQueries Exports => fixture.Services.GetRequiredService<IReservationExportQueries>();

    [LocalDbFact]
    public async Task EventExportHasBookingsOfItsTermsAndPathsWithCancelledOnes()
    {
        var user = await TestUsers.CreateAsync(fixture.Services, "Ola", "Eksportowa", confirmed: true);
        await using var db = await fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var (_, otherEvent) = await TestData.EditionAsync(db);
        var offer = await TestData.AcceptedOfferAsync(db, mainEvent);
        var otherOffer = await TestData.AcceptedOfferAsync(db, otherEvent);
        var slot = await TestData.SlotAsync(db, offer, mainEvent, capacity: 20);
        var otherSlot = await TestData.SlotAsync(db, otherOffer, otherEvent, capacity: 20);
        offer.FinishPlanning(1, "coordinator-1", TestData.Now);
        otherOffer.FinishPlanning(1, "coordinator-1", TestData.Now);
        var path = EducationPath.Create(
            mainEvent, new PathDetails("Ścieżka eksportu", null, null, null, TestData.FirstDay, "Hol", null, PathMode.Limited, 10, ReservationKinds.All),
            [PathTerm.From(slot, mainEvent.Id)]);
        path.Publish();
        db.Paths.Add(path);
        await db.SaveChangesAsync();

        var first = Reservation.Create(user.Id, slot, Two, TestData.Now);
        var cancelled = Reservation.Create(user.Id, slot, Two, TestData.Now.AddMinutes(5));
        var onPath = Reservation.Create(user.Id, path, Two, TestData.Now);
        var elsewhere = Reservation.Create(user.Id, otherSlot, Two, TestData.Now);
        cancelled.Cancel(byOrganizer: true, "Zmiana planu.", TestData.Now);
        db.Reservations.AddRange(first, cancelled, onPath, elsewhere);
        await db.SaveChangesAsync();

        var export = await Exports.EventAsync(mainEvent.Id);

        Assert.NotNull(export);
        Assert.Equal("Piknik", export.NamePl);
        var term = Assert.Single(export.Terms);
        Assert.Equal(slot.Id, term.Term.SlotId);
        Assert.Equal([first.Id, cancelled.Id], term.Reservations.Select(r => r.Id));
        Assert.Equal(("Ola Eksportowa", user.Email), (term.Reservations[0].PersonName, term.Reservations[0].Email));
        Assert.Equal((ReservationStatus.CancelledByOrganizer, "Zmiana planu."), (term.Reservations[1].Status, term.Reservations[1].CancellationNote));
        var onlyPath = Assert.Single(export.Paths);
        Assert.Equal([onPath.Id], onlyPath.Reservations.Select(r => r.Id));
        Assert.Equal(3, export.Rows);
        Assert.Null(await Exports.EventAsync(int.MaxValue));
    }
}