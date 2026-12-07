using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Accounts;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Privacy;
using UbbEvents.Domain.Registrations;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Accounts;

[Collection(DatabaseCollection.Name)]
public sealed class PersonalDataExportTests(DatabaseFixture fixture)
{
    [LocalDbFact]
    public async Task ExportContainsReservationsWaitlistConsentsAndLeading()
    {
        var user = await TestUsers.CreateAsync(fixture.Services, "Ola", "Eksport", confirmed: true);
        int offerId, reservationId, versionNo;
        await using (var db = await fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync())
        {
            var (_, mainEvent) = await TestData.EditionAsync(db);
            var offer = await TestData.AcceptedOfferAsync(db, mainEvent);
            var slot = await TestData.SlotAsync(db, offer, mainEvent, capacity: 20);
            var group = new ReservationDetails(ReservationKind.Group, 10, 1, "Szkoła nr 1", "ul. Szkolna 1", "Klasa 3b");
            var reservation = Reservation.Create(user.Id, slot, group, TestData.Now);
            db.Reservations.Add(reservation);
            db.WaitlistEntries.Add(WaitlistEntry.Create(user.Id, slot, new ReservationDetails(ReservationKind.Private, 2), TestData.Now));
            await db.SaveChangesAsync();
            var clause = await db.PrivacyClauseVersions.OrderBy(v => v.Id).FirstAsync();
            db.Consents.Add(Consent.ForReservation(user.Id, clause.Id, reservation.Id, TestData.Now));
            await db.SaveChangesAsync();
            await db.Set<OfferLeader>().Where(l => l.OfferId == offer.Id).ExecuteUpdateAsync(s => s.SetProperty(l => l.Email, user.Email!));
            (offerId, reservationId, versionNo) = (offer.Id, reservation.Id, clause.VersionNo);
        }

        var data = (await fixture.Services.GetRequiredService<IAccountDirectory>().PersonalDataAsync(user.Id))!;

        Assert.Equal(user.Email, data.Account["Email"]);
        var booked = Assert.Single(data.Reservations);
        Assert.Equal(
            (reservationId, "Group", "Confirmed", 10, "Szkoła nr 1", "Klasa 3b"),
            (booked.Id, booked.Kind, booked.Status, booked.Participants, booked.InstitutionName, booked.GroupDescription));
        var waiting = Assert.Single(data.Waitlist);
        Assert.Equal(("Private", 2), (waiting.Kind, waiting.Participants));
        var consent = Assert.Single(data.Consents);
        Assert.Equal((versionNo, "Reservation", (int?)reservationId), (consent.ClauseVersion, consent.Context, consent.ReservationId));
        Assert.NotEmpty(data.Leading);
        Assert.All(data.Leading, l => Assert.Equal((offerId, user.Email), (l.OfferId, l.Email)));
    }
}
