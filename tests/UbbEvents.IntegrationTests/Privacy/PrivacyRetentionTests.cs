using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Editions;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Audit;
using UbbEvents.Application.Privacy;
using UbbEvents.Domain.Audit;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Privacy;
using UbbEvents.Domain.Registrations;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.Infrastructure.Security;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Privacy;

[Collection(DatabaseCollection.Name)]
public sealed class PrivacyRetentionTests(DatabaseFixture fixture)
{
    private IPrivacyRetention Retention => fixture.Services.GetRequiredService<IPrivacyRetention>();

    private Task<AppDbContext> DbAsync() => fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    [LocalDbFact]
    public async Task AnonymizationClearsPersonalDataOfOneEditionOnce()
    {
        var user = await TestUsers.CreateAsync(fixture.Services, "Ola", "Anonimowa", confirmed: true);
        int editionId, reservationId, otherReservationId, pathReservationId, offerId, otherOfferId, proposalId, otherSlotId;
        await using (var db = await DbAsync())
        {
            var (edition, mainEvent) = await TestData.EditionAsync(db);
            var (_, otherEvent) = await TestData.EditionAsync(db);
            var offer = await TestData.AcceptedOfferAsync(db, mainEvent);
            var otherOffer = await TestData.AcceptedOfferAsync(db, otherEvent);
            var slot = await TestData.SlotAsync(db, offer, mainEvent, capacity: 20);
            var otherSlot = await TestData.SlotAsync(db, otherOffer, otherEvent, capacity: 20);
            var group = new ReservationDetails(ReservationKind.Group, 10, 1, "Szkoła nr 1", "ul. Szkolna 1", "Klasa 3b", NeedsBusParking: true);
            var reservation = Reservation.Create(user.Id, slot, group, TestData.Now);
            reservation.Cancel(byOrganizer: true, "Odwołane przez organizatora.", TestData.Now);
            var otherReservation = Reservation.Create(user.Id, otherSlot, group, TestData.Now);
            var path = EducationPath.Create(
                mainEvent, new PathDetails("Ścieżka do anonimizacji", null, null, null, TestData.FirstDay, "Hol", null, PathMode.Limited, 10, ReservationKinds.All),
                [PathTerm.From(slot, mainEvent.Id)]);
            path.Publish();
            db.Paths.Add(path);
            await db.SaveChangesAsync();
            var onPath = Reservation.Create(user.Id, path, new ReservationDetails(ReservationKind.Private, 2), TestData.Now);
            db.Reservations.AddRange(reservation, otherReservation, onPath);
            var two = new ReservationDetails(ReservationKind.Private, 2);
            db.WaitlistEntries.AddRange(WaitlistEntry.Create(user.Id, slot, two, TestData.Now), WaitlistEntry.Create(user.Id, otherSlot, two, TestData.Now));
            using (ActorContext.Use(new Actor(user.Id, [], HasTwoFactor: false)))
            {
                await db.SaveChangesAsync();
            }

            var clause = await db.PrivacyClauseVersions.OrderBy(v => v.Id).FirstAsync();
            db.Consents.AddRange(
                Consent.ForReservation(user.Id, clause.Id, reservation.Id, TestData.Now),
                Consent.ForReservation(user.Id, clause.Id, otherReservation.Id, TestData.Now));
            var proposal = OfferChangeRequest.Create(
                offer.Id, offer.AuthorId!,
                new OfferChange("Drukowanie 3D", 90, 2, 20, null, null, [new OfferLeaderData(null, "Ewa", "Nowak", "ewa@example.com")], []),
                TestData.Now);
            db.OfferChangeRequests.Add(proposal);
            await db.SaveChangesAsync();
            (editionId, reservationId, otherReservationId, pathReservationId, offerId, otherOfferId, proposalId, otherSlotId) =
                (edition.Id, reservation.Id, otherReservation.Id, onPath.Id, offer.Id, otherOffer.Id, proposal.Id, otherSlot.Id);
        }

        var result = await Retention.AnonymizeEditionAsync(editionId, TestData.Now);
        var again = await Retention.AnonymizeEditionAsync(editionId, TestData.Now);

        Assert.Equal(new EditionAnonymization(2, 1, 1, 1), result);
        Assert.Null(again);
        await using var check = await DbAsync();
        var cleared = await check.Reservations.SingleAsync(r => r.Id == reservationId);
        Assert.Equal((null, null, null), (cleared.UserId, cleared.GroupDescription, cleared.CancellationNote));
        Assert.Equal(("Szkoła nr 1", "ul. Szkolna 1", 10, true), (cleared.InstitutionName, cleared.InstitutionAddress, cleared.ParticipantsCount, cleared.NeedsBusParking));
        Assert.Equal(user.Id, (await check.Reservations.SingleAsync(r => r.Id == otherReservationId)).UserId);
        Assert.Null((await check.Reservations.SingleAsync(r => r.Id == pathReservationId)).UserId);
        var leader = await check.Set<OfferLeader>().SingleAsync(l => l.OfferId == offerId);
        Assert.Equal((OfferLeader.AnonymizedFirstName, OfferLeader.AnonymizedLastName), (leader.FirstName, leader.LastName));
        Assert.Equal($"{OfferLeader.AnonymizedEmailPrefix}{leader.Id}{OfferLeader.AnonymizedEmailDomain}", leader.Email);
        Assert.False(OfferLeader.IsAnonymizedEmail((await check.Set<OfferLeader>().SingleAsync(l => l.OfferId == otherOfferId)).Email));
        Assert.True(OfferLeader.IsAnonymizedEmail((await check.OfferChangeRequests.SingleAsync(c => c.Id == proposalId)).Proposed.Leaders[0].Email));
        Assert.Equal([otherSlotId], await check.WaitlistEntries.Where(w => w.UserId == user.Id).Select(w => w.SlotId).ToListAsync());
        Assert.NotNull((await check.Editions.SingleAsync(e => e.Id == editionId)).AnonymizedAt);
        var key = editionId.ToString(CultureInfo.InvariantCulture);
        var entry = await check.AuditEntries.SingleAsync(e => e.Action == AuditAction.Anonymize && e.EntityId == key);
        Assert.Null(entry.UserId);
        Assert.Contains(entry.Changes!, c => c.Field == "Reservations" && c.After == "2");

        var linked = await check.Consents.Where(c => c.UserId == user.Id && c.ReservationId != null).Select(c => c.ReservationId).ToListAsync();
        Assert.Equal([otherReservationId], linked);
        var keys = new[] { reservationId, otherReservationId }.Select(id => id.ToString(CultureInfo.InvariantCulture)).ToList();
        var logged = await check.AuditEntries.Where(e => e.EntityType == AuditEntities.Reservation && keys.Contains(e.EntityId!)).ToListAsync();
        Assert.Contains(logged, e => e.EntityId == keys[0]);
        Assert.All(logged.Where(e => e.EntityId == keys[0]), e => Assert.Null(e.UserId));
        Assert.Contains(logged, e => e.EntityId == keys[1] && e.UserId == user.Id);
        Assert.Contains(logged.SelectMany(e => e.Changes ?? []), c => c.Field == nameof(Reservation.UserId) && c.Hidden && c.After is null);
    }

    [LocalDbFact]
    public async Task EachLeaderGetsAnAddressWithItsOwnNumber()
    {
        int editionId, offerId;
        await using (var db = await DbAsync())
        {
            var (edition, mainEvent) = await TestData.EditionAsync(db);
            var type = await db.ActivityTypes.SingleAsync(x => x.NamePl == "Warsztat");
            var content = new OfferContent(
                mainEvent.Id, type.Id, null, (await db.ScienceFields.OrderBy(x => x.Id).FirstAsync()).Id,
                (await db.TargetGroups.OrderBy(x => x.Id).FirstAsync()).Id, "Druk 3D", "Opis.", 60, 1, 20, null, null);
            var offer = Offer.Create(
                await TestData.AdminIdAsync(db), content, type,
                [new OfferLeaderData(null, "Jan", "Kowal", "jan@example.com"), new OfferLeaderData(null, "Ewa", "Nowak", "ewa@example.com")], [],
                TestData.Now);
            db.Offers.Add(offer);
            await db.SaveChangesAsync();
            (editionId, offerId) = (edition.Id, offer.Id);
        }

        await Retention.AnonymizeEditionAsync(editionId, TestData.Now);

        await using var check = await DbAsync();
        var leaders = await check.Set<OfferLeader>().Where(l => l.OfferId == offerId).ToListAsync();
        Assert.Equal(2, leaders.Count);
        Assert.All(leaders, l => Assert.Equal($"{OfferLeader.AnonymizedEmailPrefix}{l.Id}{OfferLeader.AnonymizedEmailDomain}", l.Email));
    }

    [LocalDbFact]
    public async Task EditionIsDueOnlyAfterItsLastDayAndBeforeAnonymization()
    {
        int ended, anonymized;
        await using (var db = await DbAsync())
        {
            var (first, _) = await TestData.EditionAsync(db);
            var (second, _) = await TestData.EditionAsync(db);
            db.Entry(second).Property(e => e.AnonymizedAt).CurrentValue = TestData.Now;
            await db.SaveChangesAsync();
            (ended, anonymized) = (first.Id, second.Id);
        }

        var onLastDay = await Retention.EditionsEndedByAsync(TestData.LastDay);
        var dayBefore = await Retention.EditionsEndedByAsync(TestData.LastDay.AddDays(-1));

        Assert.Contains(ended, onLastDay);
        Assert.DoesNotContain(anonymized, onLastDay);
        Assert.DoesNotContain(ended, dayBefore);
        var details = await fixture.Services.GetRequiredService<IEditionQueries>().GetAsync(anonymized, TestData.FirstDay);
        Assert.Equal(TestData.Now, details!.AnonymizedAt);
    }

    [LocalDbFact]
    public async Task OldAuditEntriesAreDeletedInBatches()
    {
        var marker = "Retencja-" + Guid.NewGuid().ToString("N")[..8];
        var old = new DateTimeOffset(2001, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await using (var db = await DbAsync())
        {
            db.AuditEntries.AddRange(
                AuditEntry.Create(old, null, AuditAction.Update, marker, "1"),
                AuditEntry.Create(old.AddDays(1), null, AuditAction.Update, marker, "2"),
                AuditEntry.Create(old.AddDays(1), null, AuditAction.Update, marker, "3"),
                AuditEntry.Create(old.AddMonths(2), null, AuditAction.Update, marker, "4"));
            await db.SaveChangesAsync();
        }

        var deleted = await Retention.DeleteAuditEntriesAsync(old.AddMonths(1), batchSize: 2);

        Assert.True(deleted >= 3);
        await using var check = await DbAsync();
        Assert.Equal(["4"], await check.AuditEntries.Where(e => e.EntityType == marker).Select(e => e.EntityId!).ToListAsync());
    }
}