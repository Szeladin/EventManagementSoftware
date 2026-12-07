using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Common;
using UbbEvents.Application.Privacy;
using UbbEvents.Application.Reservations;
using UbbEvents.Application.Security;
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

public sealed class ReservationUseCaseTests
{
    private const string User = "u1";
    private const int SlotId = 50;
    private const int EventId = 4;
    private static readonly DateOnly Day = new(2030, 5, 20);
    private static readonly ReservationDetails Two = new(ReservationKind.Private, 2);

    private readonly FakeTimeProvider time = new(new DateTimeOffset(2030, 5, 10, 8, 0, 0, TimeSpan.Zero));
    private readonly FakeDatabase database = new();
    private readonly FakeIdentity identity = new();
    private readonly Clauses clauses = new();
    private readonly FakeWaitlistSignal signal = new();
    private readonly MainEvent mainEvent;
    private readonly Offer offer;

    private sealed class Clauses : IPrivacyClauses
    {
        public List<PrivacyClauseVersion> Versions { get; } = [];

        public Task<IReadOnlyList<PrivacyClauseVersion>> ListVersionsAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PrivacyClauseVersion>>(Versions);
    }

    public ReservationUseCaseTests()
    {
        var edition = Edition.Create("Festiwal Nauki", null, null, null, Day, Day.AddDays(2)).WithId(1);
        mainEvent = edition.AddMainEvent("Piknik", null, null, null, Day, Day.AddDays(2)).WithId(EventId);
        edition.SetTimeWindow(TimeWindowKind.Registration, new DateOnly(2030, 5, 1), new DateOnly(2030, 5, 19));
        edition.Publish();
        database.Editions.Store(1, edition);

        var type = (ActivityType)DictionaryEntry.Create(DictionaryKind.ActivityType, "Warsztat", null, 1).WithId(3);
        var content = new OfferContent(EventId, 3, null, 8, 9, "Druk 3D", "Opis.", 90, 1, 10, null, null);
        offer = Offer.Create("author", content, type, [new OfferLeaderData(null, "Anna", "Nowak", "anna@example.com")], [], time.GetUtcNow());
        offer.Submit(type, "author", time.GetUtcNow());
        offer.Decide(OfferDecision.Accept, null, "d-1", time.GetUtcNow());
        var slot = Slot.Plan(offer, mainEvent, new SlotTerm(Day, new TimeOnly(10, 0), null, 7, 10)).WithId(SlotId);
        database.Reservations.Slots[SlotId] = new SlotToReserve(slot, EventId, "Druk 3D", "A, sala 016");
        database.Reservations.FreePlaces[SlotId] = 10;

        database.Accounts.Add(User);
        identity.Add(User);
        clauses.Versions.Add(PrivacyClauseVersion.Create(1, "Klauzula", null, new DateOnly(2030, 1, 1), new DateOnly(2030, 1, 1), null, DateTimeOffset.MinValue).WithId(5));
    }

    private ReservationEmails Emails => new(identity, new FakeComposer(), new FakeReservationLinks());

    private Task<Result<int>> ReserveAsync(ReservationDetails? details = null, bool clause = true, string user = User) =>
        new ReserveSlot(database, clauses, Emails, Access.As(user), time).ExecuteAsync(new ReserveSlotInput(SlotId, details ?? Two, clause));

    private Task<Result> ChangeAsync(int places, string user = User) =>
        new ChangeReservation(database, signal, Access.As(user), time).ExecuteAsync(new ChangeReservationInput(7, new ReservationDetails(ReservationKind.Private, places)));

    private Task<Result> CancelAsync(string user = User) => new CancelReservation(database, Emails, signal, Access.As(user), time).ExecuteAsync(7);

    private async Task<Reservation> ReservedAsync()
    {
        Assert.True((await ReserveAsync()).Succeeded);
        database.Emails.Queued.Clear();
        return Assert.Single(database.Reservations.Added).WithId(7);
    }

    [Fact]
    public async Task ReservationTakesPlacesSavesConsentAndSendsConfirmation()
    {
        var result = await ReserveAsync();

        Assert.True(result.Succeeded);
        var reservation = Assert.Single(database.Reservations.Added);
        Assert.Equal((User, SlotId, 2), (reservation.UserId, reservation.SlotId, reservation.Places));
        Assert.Equal(8, database.Reservations.FreePlaces[SlotId]);
        var consent = Assert.Single(database.Consents.Added);
        Assert.Equal((User, 5, ConsentContext.Reservation), (consent.UserId, consent.ClauseVersionId, consent.Context));
        var email = Assert.Single(database.Emails.Queued);
        Assert.Equal(($"{User}@test.local", EmailKinds.ReservationConfirmed), (email.To, email.Subject));
        Assert.Equal(1, database.Transactions);
    }

    [Fact]
    public async Task WithoutClauseInForceThereIsNoConsent()
    {
        clauses.Versions.Clear();

        Assert.True((await ReserveAsync()).Succeeded);

        Assert.Empty(database.Consents.Added);
    }

    private static readonly ReservationDetails School = new(ReservationKind.Group, 3, 1, "SP 5", null, "klasa 6b");

    [Fact]
    public async Task SecondPrivateReservationIsRejectedAndReturnsPlaces()
    {
        var first = await ReservedAsync();

        Assert.Equal(AppErrors.PrivateReservationExists, (await ReserveAsync()).Error);
        Assert.Single(database.Reservations.Added);
        Assert.Equal(8, database.Reservations.FreePlaces[SlotId]);
        Assert.Empty(database.Emails.Queued);

        Assert.True((await ReserveAsync(School)).Succeeded);
        first.Cancel(byOrganizer: false, null, time.GetUtcNow());
        Assert.True((await ReserveAsync()).Succeeded);
    }

    [Fact]
    public async Task FormOfferesOnlyGroupsOnceThePrivateReservationExists()
    {
        await ReservedAsync();
        Assert.Equal((ReserveBlocker.None, ReservationKinds.Group), ((await FormAsync())!.Blocker, (await FormAsync())!.AllowedKinds));

        database.Reservations.Slots[SlotId].Slot.Change(
            offer, mainEvent, new SlotTerm(Day, new TimeOnly(10, 0), null, 7, 10, ReservationKinds.Private));
        var form = (await FormAsync())!;
        Assert.Equal(ReserveBlocker.PrivateReserved, form.Blocker);
        Assert.False(form.CanJoinWaitlist);
    }

    [Fact]
    public async Task NoPlacesSavesNothing()
    {
        database.Reservations.FreePlaces[SlotId] = 1;

        var result = await ReserveAsync();

        Assert.Equal(AppErrors.NoPlaces, result.Error);
        Assert.Empty(database.Reservations.Added);
        Assert.Empty(database.Emails.Queued);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task ClauseMustBeAccepted()
    {
        var result = await ReserveAsync(clause: false);

        Assert.Equal(AppErrors.ClauseRequired, result.Error);
        Assert.Equal(0, database.Transactions);
    }

    [Fact]
    public async Task BlockedAccountCannotReserve()
    {
        database.Accounts.Stored[User].Block("admin", isAdmin: false, anotherActiveAdminExists: true);

        var result = await ReserveAsync();

        Assert.Equal(DomainErrors.AccountBlocked, result.Error);
        Assert.Equal(10, database.Reservations.FreePlaces[SlotId]);
    }

    [Fact]
    public async Task TermOutsideProgramIsNotFound()
    {
        database.Reservations.Slots.Clear();

        Assert.Equal(AppErrors.NotFound, (await ReserveAsync()).Error);
    }

    [Fact]
    public async Task ClosedRegistrationIsRejected()
    {
        time.SetUtcNow(new DateTimeOffset(2030, 5, 20, 7, 0, 0, TimeSpan.Zero));

        Assert.Equal(DomainErrors.RegistrationUnavailable, (await ReserveAsync()).Error);
    }

    [Fact]
    public async Task ChangeTakesOrReturnsOnlyTheDifference()
    {
        await ReservedAsync();

        Assert.True((await ChangeAsync(5)).Succeeded);
        Assert.Equal(5, database.Reservations.FreePlaces[SlotId]);

        Assert.True((await ChangeAsync(1)).Succeeded);
        Assert.Equal(9, database.Reservations.FreePlaces[SlotId]);
        Assert.Equal(1, database.Reservations.Added[0].Places);
        Assert.Equal(2, signal.Signals);
    }

    [Fact]
    public async Task ChangeWithoutPlacesIsRejected()
    {
        await ReservedAsync();
        database.Reservations.FreePlaces[SlotId] = 1;

        Assert.Equal(AppErrors.NoPlaces, (await ChangeAsync(5)).Error);
        Assert.Equal(1, database.Reservations.FreePlaces[SlotId]);
    }

    [Fact]
    public async Task ChangeAfterDeadlineIsRejected()
    {
        var reservation = await ReservedAsync();
        time.SetUtcNow(new DateTimeOffset(2030, 5, 20, 7, 0, 0, TimeSpan.Zero));

        Assert.Equal(DomainErrors.ChangeDeadlinePassed, (await ChangeAsync(3)).Error);
        Assert.Equal(DomainErrors.ChangeDeadlinePassed, (await CancelAsync()).Error);
        Assert.True(reservation.IsActive);
        Assert.Equal(8, database.Reservations.FreePlaces[SlotId]);
        Assert.Equal(0, signal.Signals);
    }

    [Fact]
    public async Task BlockedAccountCannotChangeButCanCancel()
    {
        var reservation = await ReservedAsync();
        database.Accounts.Stored[User].Block("admin", isAdmin: false, anotherActiveAdminExists: true);

        Assert.Equal(DomainErrors.AccountBlocked, (await ChangeAsync(3)).Error);
        Assert.Equal(DomainErrors.AccountBlocked, (await ChangeAsync(1)).Error);
        Assert.Equal((2, 8), (reservation.Places, database.Reservations.FreePlaces[SlotId]));

        Assert.True((await CancelAsync()).Succeeded);
        Assert.Equal(10, database.Reservations.FreePlaces[SlotId]);
    }

    [Fact]
    public async Task ReservationOfAnotherAccountIsNotFound()
    {
        await ReservedAsync();
        database.Accounts.Add("u2");

        Assert.Equal(AppErrors.NotFound, (await ChangeAsync(3, user: "u2")).Error);
        Assert.Equal(AppErrors.NotFound, (await CancelAsync(user: "u2")).Error);
        Assert.True(database.Reservations.Added[0].IsActive);
    }

    [Fact]
    public async Task CancelReturnsPlacesAndSendsEmail()
    {
        var reservation = await ReservedAsync();

        Assert.True((await CancelAsync()).Succeeded);

        Assert.Equal(ReservationStatus.CancelledByUser, reservation.Status);
        Assert.Equal(10, database.Reservations.FreePlaces[SlotId]);
        Assert.Equal(EmailKinds.ReservationCancelled, Assert.Single(database.Emails.Queued).Subject);
        Assert.Equal(1, signal.Signals);
    }

    [Fact]
    public async Task WithZeroDaysMyReservationCanChangeUntilItStarts()
    {
        var queries = new Queries();
        queries.Rows.Add(Row(1, new DateOnly(2030, 5, 10)) with { ChangeDeadlineDays = 0 });
        var list = new ListMyReservations(queries, Access.As(User), time);

        time.SetUtcNow(new DateTimeOffset(2030, 5, 10, 9, 59, 0, TimeSpan.Zero));
        Assert.True(Assert.Single(await list.ExecuteAsync()).CanChange);

        time.SetUtcNow(new DateTimeOffset(2030, 5, 10, 10, 0, 0, TimeSpan.Zero));
        Assert.False(Assert.Single(await list.ExecuteAsync()).CanChange);
    }

    [Fact]
    public async Task MyReservationsComeUpcomingFirstWithChangeInfo()
    {
        var queries = new Queries();
        queries.Rows.Add(Row(1, new DateOnly(2030, 5, 1)));
        queries.Rows.Add(Row(2, new DateOnly(2030, 5, 25)));
        queries.Rows.Add(Row(3, new DateOnly(2030, 5, 11)));
        queries.Rows.Add(Row(4, new DateOnly(2030, 5, 20)) with { Status = ReservationStatus.CancelledByUser });
        queries.Rows.Add(Row(5, new DateOnly(2030, 5, 5)));

        var mine = await new ListMyReservations(queries, Access.As(User), time).ExecuteAsync();

        Assert.Equal([3, 4, 2, 5, 1], mine.Select(r => r.Row.Id));
        Assert.Equal([true, false, true, false, false], mine.Select(r => r.CanChange));
        Assert.Equal(new DateOnly(2030, 5, 10), mine[0].LastChangeDay);
        Assert.Equal(User, queries.AskedFor);
    }

    [Fact]
    public async Task CalendarHasOnlyUpcomingConfirmedReservations()
    {
        var queries = new Queries();
        queries.Rows.Add(Row(1, new DateOnly(2030, 5, 20)));
        queries.Rows.Add(Row(2, new DateOnly(2030, 5, 1)));
        queries.Rows.Add(Row(3, new DateOnly(2030, 5, 20)) with { Status = ReservationStatus.CancelledByUser });
        queries.Rows.Add(Row(4, new DateOnly(2030, 5, 20)) with { SlotCancelled = true });
        queries.Rows.Add(Row(5, new DateOnly(2030, 5, 10)));
        var calendar = new ListMyCalendar(new ListMyReservations(queries, Access.As(User), time), Access.As(User), time);

        Assert.Equal([5, 1], (await calendar.ExecuteAsync()).Select(r => r.Row.Id));
        Assert.Equal([1], (await calendar.ExecuteAsync(1)).Select(r => r.Row.Id));
        Assert.Empty(await calendar.ExecuteAsync(2));
        Assert.Equal(User, queries.AskedFor);
    }

    private Task<ReservationForm?> FormAsync() => new GetReservationForm(database, Access.As(User), time).ExecuteAsync(SlotId);

    [Fact]
    public async Task FormShowsTermPlacesOwnReservationsAndChangeDeadline()
    {
        await ReservedAsync();

        var form = await FormAsync();

        Assert.NotNull(form);
        Assert.Equal(("Druk 3D", "A, sala 016", 10, 10, 1), (form.Title, form.Place, form.Capacity, form.FreePlaces, form.MyActiveReservations));
        Assert.Equal(new DateOnly(2030, 5, 19), form.LastChangeDay);
        Assert.Equal(ReserveBlocker.None, form.Blocker);
        Assert.True(form.Booking.CanReserve && form.Booking.Allows(ReservationKind.Group));
    }

    [Fact]
    public async Task FormTellsWhyBookingIsImpossible()
    {
        var slot = database.Reservations.Slots[SlotId].Slot;
        slot.RecountPlaces(10);
        Assert.Equal(ReserveBlocker.Full, (await FormAsync())!.Blocker);

        time.SetUtcNow(new DateTimeOffset(2030, 5, 20, 7, 0, 0, TimeSpan.Zero));
        Assert.Equal(ReserveBlocker.Closed, (await FormAsync())!.Blocker);

        slot.Cancel(null);
        Assert.Equal(ReserveBlocker.NotReservable, (await FormAsync())!.Blocker);

        database.Accounts.Stored[User].Block("admin", isAdmin: false, anotherActiveAdminExists: true);
        Assert.Equal(ReserveBlocker.AccountBlocked, (await FormAsync())!.Blocker);
    }

    [Fact]
    public async Task FormOfTermOutsideProgramIsMissing()
    {
        database.Reservations.Slots.Clear();

        Assert.Null(await FormAsync());
    }

    [Fact]
    public async Task FormOfUnpublishedEditionIsMissing()
    {
        Assert.NotNull(await FormAsync());

        (await database.Editions.FindAsync(1))!.Unpublish(0);

        Assert.Null(await FormAsync());
    }

    [Fact]
    public async Task MyWaitlistIsOwnAndOrderedByDate()
    {
        static MyWaitlistRow Waiting(int id, int day, int hour) => new(
            id, SlotId, 1, "Druk 3D", new DateOnly(2030, 5, day), new TimeOnly(hour, 0), new TimeOnly(hour + 1, 0), "A, sala 016", 2, 1);
        var queries = new Queries();
        queries.Waitlist.AddRange([Waiting(1, 21, 9), Waiting(2, 20, 12), Waiting(4, 20, 9), Waiting(3, 20, 9)]);

        var rows = await new ListMyWaitlist(queries, Access.As(User)).ExecuteAsync();

        Assert.Equal([3, 4, 2, 1], rows.Select(r => r.Id));
        Assert.Equal(User, queries.AskedFor);
        await Assert.ThrowsAsync<AccessDeniedException>(() => new ListMyWaitlist(queries, Access.Guard(null)).ExecuteAsync());
    }

    private static MyReservationRow Row(int id, DateOnly day) => new(
        id, SlotId, 1, "Druk 3D", day, new TimeOnly(10, 0), new TimeOnly(11, 30), "A, sala 016", ReservationKind.Private,
        2, 0, null, null, null, false, ReservationStatus.Confirmed, null, false, 1);

    private sealed class Queries : IReservationQueries
    {
        public List<MyReservationRow> Rows { get; } = [];

        public string? AskedFor { get; private set; }

        public Task<IReadOnlyList<MyReservationRow>> MineAsync(string userId, CancellationToken ct = default)
        {
            AskedFor = userId;
            return Task.FromResult<IReadOnlyList<MyReservationRow>>(Rows);
        }

        public Task<IReadOnlyList<PanelTermRow>> TermsAsync(int mainEventId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PanelTermRow>>([]);

        public Task<PanelTerm?> TermAsync(int slotId, CancellationToken ct = default) => Task.FromResult<PanelTerm?>(null);

        public Task<IReadOnlyList<PanelPathRow>> PathsAsync(int mainEventId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PanelPathRow>>([]);

        public Task<PanelPath?> PathAsync(int pathId, CancellationToken ct = default) => Task.FromResult<PanelPath?>(null);

        public List<MyWaitlistRow> Waitlist { get; } = [];

        public Task<IReadOnlyList<MyWaitlistRow>> MyWaitlistAsync(string userId, CancellationToken ct = default)
        {
            AskedFor = userId;
            return Task.FromResult<IReadOnlyList<MyWaitlistRow>>(Waitlist);
        }
    }
}