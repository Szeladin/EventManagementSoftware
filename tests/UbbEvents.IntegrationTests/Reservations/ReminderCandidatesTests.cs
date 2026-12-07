using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Persistence;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.Infrastructure.Reservations;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Reservations;

[Collection(DatabaseCollection.Name)]
public sealed class ReminderCandidatesTests(DatabaseFixture fixture)
{
    private static readonly ReservationDetails Two = new(ReservationKind.Private, 2);

    private async Task<int[]> CandidatesAsync(DateOnly today, IReadOnlyCollection<int> mine)
    {
        await using var work = await fixture.Services.GetRequiredService<IUnitOfWorkFactory>().BeginAsync();
        return [.. (await work.Reservations.ReminderCandidatesAsync(today)).Select(c => c.ReservationId).Where(mine.Contains)];
    }

    [LocalDbFact]
    public async Task CandidatesAreConfirmedUnremindedBookingsInTheWindow()
    {
        var user = await TestUsers.CreateAsync(fixture.Services, "Ola", "Przypominana", confirmed: true);
        await using var db = await fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        var (edition, mainEvent) = await TestData.EditionAsync(db);
        var (silent, silentEvent) = await TestData.EditionAsync(db);
        silent.UpdateReservationSettings(silent.ChangeDeadlineDays, 0);
        var offer = await TestData.AcceptedOfferAsync(db, mainEvent);
        var cancelledOffer = await TestData.AcceptedOfferAsync(db, mainEvent);
        var silentOffer = await TestData.AcceptedOfferAsync(db, silentEvent);
        var slot = await TestData.SlotAsync(db, offer, mainEvent, capacity: 20);
        var location = await db.Locations.OrderBy(x => x.Id).FirstAsync();
        var cancelledSlot = Slot.Plan(cancelledOffer, mainEvent, new SlotTerm(TestData.FirstDay, new TimeOnly(12, 0), null, location.Id, 20));
        db.Slots.Add(cancelledSlot);
        var silentSlot = await TestData.SlotAsync(db, silentOffer, silentEvent, capacity: 20);
        offer.FinishPlanning(1, "coordinator-1", TestData.Now);
        await db.SaveChangesAsync();

        PathDetails Path(string name) => new(name, null, null, null, TestData.FirstDay, "Hol", null, PathMode.Limited, 10, ReservationKinds.All);
        var path = EducationPath.Create(mainEvent, Path("Ścieżka z przypomnieniem"), [PathTerm.From(slot, mainEvent.Id)]);
        var cancelledPath = EducationPath.Create(mainEvent, Path("Ścieżka odwołana"), [PathTerm.From(slot, mainEvent.Id)]);
        path.Publish();
        cancelledPath.Publish();
        db.Paths.AddRange(path, cancelledPath);
        await db.SaveChangesAsync();

        var due = Reservation.Create(user.Id, slot, Two, TestData.Now);
        var reminded = Reservation.Create(user.Id, slot, Two, TestData.Now);
        var cancelled = Reservation.Create(user.Id, slot, Two, TestData.Now);
        var onCancelledSlot = Reservation.Create(user.Id, cancelledSlot, Two, TestData.Now);
        var turnedOff = Reservation.Create(user.Id, silentSlot, Two, TestData.Now);
        var onPath = Reservation.Create(user.Id, path, Two, TestData.Now);
        var onCancelledPath = Reservation.Create(user.Id, cancelledPath, Two, TestData.Now);
        reminded.MarkReminded(TestData.Now);
        cancelled.Cancel(byOrganizer: false, null, TestData.Now);
        Reservation[] all = [due, reminded, cancelled, onCancelledSlot, turnedOff, onPath, onCancelledPath];
        db.Reservations.AddRange(all);
        cancelledSlot.Cancel("Prowadzący zachorował.");
        cancelledPath.Cancel("Za mało chętnych.");
        await db.SaveChangesAsync();
        int[] mine = [.. all.Select(r => r.Id)];

        Assert.Equal([due.Id, onPath.Id], (await CandidatesAsync(TestData.FirstDay.AddDays(-1), mine)).Order());
        Assert.Empty(await CandidatesAsync(TestData.FirstDay.AddDays(-2), mine));
        Assert.Empty(await CandidatesAsync(TestData.FirstDay, mine));
    }

    [Fact]
    public void RemindersGoOutOnlyInDaytimeHours()
    {
        var options = new ReminderOptions();
        int[] hours = [6, 7, 19, 20];

        Assert.True(options.IsValid());
        Assert.Equal([false, true, true, false], hours.Select(options.IsSendingHour));
        Assert.False(new ReminderOptions { FirstHour = 20, LastHour = 7 }.IsValid());
        Assert.False(new ReminderOptions { BatchSize = 0 }.IsValid());
    }
}