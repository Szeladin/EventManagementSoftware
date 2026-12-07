using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Persistence;
using UbbEvents.Domain.Registrations;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Editions;

[Collection(DatabaseCollection.Name)]
public sealed class EditionReservationsTests(DatabaseFixture fixture)
{
    [LocalDbFact]
    public async Task OnlyConfirmedReservationsOnUpcomingTermsAndPathsAreCounted()
    {
        var user = await TestUsers.CreateAsync(fixture.Services, "Ola", "Rezerwująca", confirmed: true);
        int editionId, otherEditionId;
        await using (var db = await fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync())
        {
            var (edition, mainEvent) = await TestData.EditionAsync(db);
            var (other, otherEvent) = await TestData.EditionAsync(db);
            var offer = await TestData.AcceptedOfferAsync(db, mainEvent);
            var otherOffer = await TestData.AcceptedOfferAsync(db, otherEvent);
            var slot = await TestData.SlotAsync(db, offer, mainEvent, capacity: 20);
            var otherSlot = await TestData.SlotAsync(db, otherOffer, otherEvent, capacity: 20);
            var path = EducationPath.Create(
                mainEvent, new PathDetails("Ścieżka", null, null, null, TestData.FirstDay, "Hol", null, PathMode.Limited, 10, ReservationKinds.All),
                [PathTerm.From(slot, mainEvent.Id)]);
            path.Publish();
            db.Paths.Add(path);
            await db.SaveChangesAsync();
            var two = new ReservationDetails(ReservationKind.Private, 2);
            var cancelled = Reservation.Create(user.Id, slot, two, TestData.Now);
            cancelled.Cancel(byOrganizer: false, null, TestData.Now);
            db.Reservations.AddRange(
                Reservation.Create(user.Id, slot, two, TestData.Now),
                Reservation.Create(user.Id, path, two, TestData.Now),
                cancelled,
                Reservation.Create(user.Id, otherSlot, two, TestData.Now));
            await db.SaveChangesAsync();
            (editionId, otherEditionId) = (edition.Id, other.Id);
        }

        await using var work = await fixture.Services.GetRequiredService<IUnitOfWorkFactory>().BeginAsync();

        Assert.Equal(2, await work.Editions.UpcomingReservationsAsync(editionId, TestData.FirstDay));
        Assert.Equal(0, await work.Editions.UpcomingReservationsAsync(editionId, TestData.FirstDay.AddDays(1)));
        Assert.Equal(1, await work.Editions.UpcomingReservationsAsync(otherEditionId, TestData.FirstDay));
    }
}
