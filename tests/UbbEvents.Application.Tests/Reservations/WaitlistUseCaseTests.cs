using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Common;
using UbbEvents.Application.Privacy;
using UbbEvents.Application.Reservations;
using UbbEvents.Application.Tests.Accounts;
using UbbEvents.Application.Tests.Offers;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Privacy;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Application.Tests.Reservations;

public sealed class WaitlistUseCaseTests
{
    private const string Anna = "u1";
    private const string Ben = "u2";
    private const string Cleo = "u3";
    private const int SlotId = 50;
    private const int EventId = 4;
    private static readonly DateOnly Day = new(2030, 5, 20);
    private static readonly ReservationDetails Two = new(ReservationKind.Private, 2);

    private readonly FakeTimeProvider time = new(new DateTimeOffset(2030, 5, 10, 8, 0, 0, TimeSpan.Zero));
    private readonly FakeDatabase database = new();
    private readonly FakeIdentity identity = new();
    private readonly Clauses clauses = new();
    private readonly Edition edition;
    private readonly Slot slot;
    private readonly Offer offer;
    private readonly MainEvent mainEvent;

    private sealed class Clauses : IPrivacyClauses
    {
        public List<PrivacyClauseVersion> Versions { get; } = [];

        public Task<IReadOnlyList<PrivacyClauseVersion>> ListVersionsAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PrivacyClauseVersion>>(Versions);
    }

    public WaitlistUseCaseTests()
    {
        edition = Edition.Create("Festiwal Nauki", null, null, null, Day, Day.AddDays(2)).WithId(1);
        mainEvent = edition.AddMainEvent("Piknik", null, null, null, Day, Day.AddDays(2)).WithId(EventId);
        edition.SetTimeWindow(TimeWindowKind.Registration, new DateOnly(2030, 5, 1), new DateOnly(2030, 5, 19));
        edition.Publish();
        database.Editions.Store(1, edition);

        var type = (ActivityType)DictionaryEntry.Create(DictionaryKind.ActivityType, "Warsztat", null, 1).WithId(3);
        var content = new OfferContent(EventId, 3, null, 8, 9, "Druk 3D", "Opis.", 90, 1, 10, null, null);
        offer = Offer.Create("author", content, type, [new OfferLeaderData(null, "Anna", "Nowak", "anna@example.com")], [], time.GetUtcNow());
        offer.Submit(type, "author", time.GetUtcNow());
        offer.Decide(OfferDecision.Accept, null, "d-1", time.GetUtcNow());
        slot = Slot.Plan(offer, mainEvent, new SlotTerm(Day, new TimeOnly(10, 0), null, 7, 10)).WithId(SlotId);
        database.Reservations.Slots[SlotId] = new SlotToReserve(slot, EventId, "Druk 3D", "A, sala 016");
        Reserved(10);

        foreach (var user in new[] { Anna, Ben, Cleo })
        {
            database.Accounts.Add(user);
            identity.Add(user);
        }

        clauses.Versions.Add(PrivacyClauseVersion.Create(1, "Klauzula", null, new DateOnly(2030, 1, 1), new DateOnly(2030, 1, 1), null, DateTimeOffset.MinValue).WithId(5));
    }

    private void Reserved(int places)
    {
        slot.RecountPlaces(places);
        database.Reservations.FreePlaces[SlotId] = 10 - places;
    }

    private ReservationEmails Emails => new(identity, new FakeComposer(), new FakeReservationLinks());

    private Task<Result<int>> JoinAsync(string user = Anna, ReservationDetails? details = null, bool clause = true) =>
        new JoinWaitlist(database, Access.As(user), time).ExecuteAsync(new ReserveSlotInput(SlotId, details ?? Two, clause));

    private Task<int> ProcessAsync() => new ProcessWaitlist(database, clauses, Emails, time, Access.System).ExecuteAsync();

    private WaitlistEntry Waiting(string user, int places, int id, int minutesAgo)
    {
        var entry = WaitlistEntry.Create(user, slot, new ReservationDetails(ReservationKind.Private, places), time.GetUtcNow().AddMinutes(-minutesAgo)).WithId(id);
        database.Waitlist.Add(entry);
        return entry;
    }

    [Fact]
    public async Task FullTermTakesTheEntryWithoutConsentOrEmail()
    {
        var result = await JoinAsync();

        Assert.True(result.Succeeded);
        var entry = Assert.Single(database.Waitlist.Stored);
        Assert.Equal((Anna, SlotId, 2, WaitlistStatus.Waiting), (entry.UserId, entry.SlotId, entry.Places, entry.Status));
        Assert.Empty(database.Consents.Added);
        Assert.Empty(database.Emails.Queued);
    }

    [Fact]
    public async Task JoiningIsRejectedWhenPlacesAreFreeTwiceOrWithoutClause()
    {
        Assert.Equal(AppErrors.ClauseRequired, (await JoinAsync(clause: false)).Error);
        Assert.True((await JoinAsync()).Succeeded);
        Assert.Equal(AppErrors.AlreadyOnWaitlist, (await JoinAsync()).Error);

        Reserved(7);
        Assert.Equal(DomainErrors.PlacesAvailable, (await JoinAsync(Ben)).Error);
        Assert.Single(database.Waitlist.Stored);
    }

    [Fact]
    public async Task AccountWithPrivateReservationCannotJoinPrivately()
    {
        database.Reservations.Add(Reservation.Create(Anna, slot, Two, time.GetUtcNow()));

        Assert.Equal(AppErrors.PrivateReservationExists, (await JoinAsync()).Error);
        Assert.True((await JoinAsync(details: new ReservationDetails(ReservationKind.Group, 3, 1, "SP 5", null, "klasa 6b"))).Succeeded);
        Assert.True((await JoinAsync(Ben)).Succeeded);
    }

    [Fact]
    public async Task PrivateEntryOfAccountWithPrivateReservationExpiresAndTheNextOneIsBooked()
    {
        var doubled = Waiting(Anna, 2, 1, 30);
        var next = Waiting(Ben, 2, 2, 20);
        Reserved(8);
        database.Reservations.Add(Reservation.Create(Anna, slot, Two, time.GetUtcNow()));

        Assert.Equal(1, await ProcessAsync());

        Assert.Equal((WaitlistStatus.Expired, WaitlistStatus.Booked), (doubled.Status, next.Status));
        Assert.Equal(0, database.Reservations.FreePlaces[SlotId]);
        Assert.Equal([EmailKinds.WaitlistExpired, EmailKinds.WaitlistBooked], database.Emails.Queued.Select(e => e.Subject));
    }

    [Fact]
    public async Task OnlyTheOwnerLeavesTheList()
    {
        var entry = Waiting(Anna, 2, 3, 5);

        Assert.Equal(AppErrors.NotFound, (await new LeaveWaitlist(database, Access.As(Ben), time).ExecuteAsync(3)).Error);
        Assert.True(entry.IsWaiting);
        Assert.True((await new LeaveWaitlist(database, Access.As(Anna), time).ExecuteAsync(3)).Succeeded);
        Assert.Equal(WaitlistStatus.Left, entry.Status);
    }

    [Fact]
    public async Task FreedPlacesGoToTheFirstEntryThatFits()
    {
        var large = Waiting(Anna, 8, 1, 30);
        var small = Waiting(Ben, 2, 2, 20);
        Reserved(7);

        Assert.Equal(1, await ProcessAsync());

        Assert.True(large.IsWaiting);
        Assert.Equal(WaitlistStatus.Booked, small.Status);
        var reservation = Assert.Single(database.Reservations.Added);
        Assert.Equal((Ben, SlotId, 2), (reservation.UserId, reservation.SlotId, reservation.Places));
        Assert.Equal(1, database.Reservations.FreePlaces[SlotId]);
        var consent = Assert.Single(database.Consents.Added);
        Assert.Equal((Ben, 5, small.CreatedAt), (consent.UserId, consent.ClauseVersionId, consent.GivenAt));
        var email = Assert.Single(database.Emails.Queued);
        Assert.Equal(($"{Ben}@test.local", EmailKinds.WaitlistBooked), (email.To, email.Subject));
    }

    [Fact]
    public async Task SeveralEntriesShareFreedPlacesAndBlockedAccountEntryExpires()
    {
        Waiting(Anna, 2, 1, 30);
        Waiting(Ben, 2, 2, 20);
        Waiting(Cleo, 2, 3, 10);
        (await database.Accounts.FindAsync(Anna))!.Block("admin", isAdmin: false, anotherActiveAdminExists: true);
        Reserved(5);

        Assert.Equal(2, await ProcessAsync());

        Assert.Equal([Ben, Cleo], database.Reservations.Added.Select(r => r.UserId));
        Assert.Equal(WaitlistStatus.Expired, database.Waitlist.Stored[0].Status);
        Assert.DoesNotContain(database.Emails.Queued, e => e.To == $"{Anna}@test.local");
        Assert.Equal(1, database.Reservations.FreePlaces[SlotId]);
    }

    [Fact]
    public async Task EntryOfAKindTheTermNoLongerTakesExpiresAndTheNextOneIsBooked()
    {
        var group = WaitlistEntry.Create(
            Anna, slot, new ReservationDetails(ReservationKind.Group, 2, 1, "Szkoła nr 1", "ul. Szkolna 1", "klasa 3b"),
            time.GetUtcNow().AddMinutes(-30)).WithId(1);
        database.Waitlist.Add(group);
        var single = Waiting(Ben, 2, 2, 20);
        slot.Change(offer, mainEvent, new SlotTerm(Day, new TimeOnly(10, 0), null, 7, 10, ReservationKinds.Private));
        Reserved(7);

        Assert.Equal(1, await ProcessAsync());

        Assert.Equal((WaitlistStatus.Expired, WaitlistStatus.Booked), (group.Status, single.Status));
        Assert.Equal([EmailKinds.WaitlistExpired, EmailKinds.WaitlistBooked], database.Emails.Queued.Select(e => e.Subject));
        Assert.Equal(Ben, Assert.Single(database.Reservations.Added).UserId);
    }

    [Fact]
    public async Task EntriesOfCancelledTermExpireWithEmail()
    {
        var entry = Waiting(Anna, 2, 1, 30);
        slot.Cancel("Prowadzący zachorował.");

        Assert.Equal(0, await ProcessAsync());

        Assert.Equal(WaitlistStatus.Expired, entry.Status);
        Assert.Empty(database.Reservations.Added);
        Assert.Equal(EmailKinds.WaitlistExpired, Assert.Single(database.Emails.Queued).Subject);
    }

    [Fact]
    public async Task EntriesOfTermOutsideTheProgramExpireWithEmail()
    {
        var entry = Waiting(Anna, 2, 1, 30);
        database.Reservations.OutsideProgram[SlotId] = database.Reservations.Slots[SlotId];
        database.Reservations.Slots.Remove(SlotId);
        Reserved(4);

        Assert.Equal(0, await ProcessAsync());

        Assert.Equal(WaitlistStatus.Expired, entry.Status);
        Assert.Empty(database.Reservations.Added);
        Assert.Equal(EmailKinds.WaitlistExpired, Assert.Single(database.Emails.Queued).Subject);
    }

    [Fact]
    public async Task EntriesWaitUntilBookingOpens()
    {
        edition.SetTimeWindow(TimeWindowKind.Registration, new DateOnly(2030, 5, 12), new DateOnly(2030, 5, 19));
        var entry = Waiting(Anna, 2, 1, 30);
        Reserved(5);

        Assert.Equal(0, await ProcessAsync());

        Assert.True(entry.IsWaiting);
        Assert.Empty(database.Reservations.Added);
        Assert.Empty(database.Emails.Queued);
    }

    [Fact]
    public async Task FormShowsThePlaceInTheQueueAndAllowsOneEntry()
    {
        Waiting(Ben, 2, 1, 30);
        var get = new GetReservationForm(database, Access.As(Anna), time);

        var before = (await get.ExecuteAsync(SlotId))!;
        Assert.Equal((ReserveBlocker.Full, true, (int?)null), (before.Blocker, before.CanJoinWaitlist, before.MyWaitlistPosition));

        Waiting(Anna, 2, 2, 10);
        var after = (await get.ExecuteAsync(SlotId))!;
        Assert.Equal((false, (int?)2), (after.CanJoinWaitlist, after.MyWaitlistPosition));
    }

    [Fact]
    public async Task ReservingTheTermYourselfLeavesTheList()
    {
        var entry = Waiting(Anna, 2, 1, 30);
        Reserved(5);

        var reserved = await new ReserveSlot(database, clauses, Emails, Access.As(Anna), time)
            .ExecuteAsync(new ReserveSlotInput(SlotId, Two, ClauseAccepted: true));

        Assert.True(reserved.Succeeded);
        Assert.Equal(WaitlistStatus.Left, entry.Status);
    }
}