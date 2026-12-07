using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Paths;
using UbbEvents.Application.Privacy;
using UbbEvents.Application.Reservations;
using UbbEvents.Application.Security;
using UbbEvents.Application.Tests.Accounts;
using UbbEvents.Application.Tests.Offers;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Privacy;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Tests.Reservations;

public sealed class PathReservationTests
{
    private const string Anna = "u1";
    private const string Ben = "u2";
    private const string Planner = "Planowanie";
    private const int PathId = 30;
    private const int EventId = 4;
    private const int LimitedSlot = 61;
    private const int OpenSlot = 62;
    private static readonly DateOnly Day = new(2030, 5, 20);
    private static readonly ReservationDetails Two = new(ReservationKind.Private, 2);

    private readonly FakeTimeProvider time = new(new DateTimeOffset(2030, 5, 10, 8, 0, 0, TimeSpan.Zero));
    private readonly FakeDatabase database = new();
    private readonly FakeIdentity identity = new();
    private readonly FakeAccess roles = new();
    private readonly FakeWaitlistSignal signal = new();
    private readonly Clauses clauses = new();
    private readonly MainEvent mainEvent;

    private sealed class Clauses : IPrivacyClauses
    {
        public List<PrivacyClauseVersion> Versions { get; } = [];

        public Task<IReadOnlyList<PrivacyClauseVersion>> ListVersionsAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PrivacyClauseVersion>>(Versions);
    }

    public PathReservationTests()
    {
        var edition = Edition.Create("Festiwal Nauki", null, null, null, Day, Day.AddDays(2)).WithId(1);
        mainEvent = edition.AddMainEvent("Piknik", null, null, null, Day, Day.AddDays(2)).WithId(EventId);
        edition.SetTimeWindow(TimeWindowKind.Registration, new DateOnly(2030, 5, 1), new DateOnly(2030, 5, 19));
        edition.Publish();
        database.Editions.Store(1, edition);

        Path(PathMode.Limited, 10);
        roles.Roles.Add(RoleAccess.Create(BuiltInRoles.User, false, false, []));
        roles.Roles.Add(RoleAccess.Create(Planner, requiresTwoFactor: false, isScoped: false, [Permissions.PlanSchedule]));
        foreach (var user in new[] { Anna, Ben })
        {
            database.Accounts.Add(user);
            identity.Add(user);
        }

        clauses.Versions.Add(PrivacyClauseVersion.Create(1, "Klauzula", null, new DateOnly(2030, 1, 1), new DateOnly(2030, 1, 1), null, DateTimeOffset.MinValue).WithId(5));
    }

    private EducationPath Path(PathMode mode, int? capacity, int taken = 0)
    {
        PathTerm[] terms =
        [
            new(LimitedSlot, EventId, Day, new TimeOnly(10, 0), new TimeOnly(11, 0), 20, taken, false),
            new(OpenSlot, EventId, Day, new TimeOnly(11, 30), new TimeOnly(12, 30), null, 0, false),
        ];
        var details = new PathDetails("Ścieżka chemiczna", null, null, null, Day, "Hol główny", null, mode, capacity, ReservationKinds.All);
        var path = EducationPath.Create(mainEvent, details, terms).WithId(PathId);
        path.Publish();
        database.Reservations.Paths[PathId] = new PathToReserve(path, terms);
        database.Reservations.PathFree[PathId] = capacity ?? 1000;
        database.Reservations.FreePlaces[LimitedSlot] = 20;
        database.Paths.Stored.Clear();
        database.Paths.Add(path);
        return path;
    }

    private ReservationEmails Emails => new(identity, new FakeComposer(), new FakeReservationLinks());

    private Task<Result<int>> ReserveAsync(string user = Anna, ReservationDetails? details = null) =>
        new ReservePath(database, clauses, Emails, Access.As(user), time).ExecuteAsync(new ReservePathInput(PathId, details ?? Two, true));

    private Task<PathReservationForm?> FormAsync(string user = Anna) =>
        new GetPathReservationForm(database, Access.As(user), time).ExecuteAsync(PathId);

    private async Task<Reservation> ReservedAsync(string user = Anna, int id = 7)
    {
        Assert.True((await ReserveAsync(user)).Succeeded);
        database.Emails.Queued.Clear();
        return database.Reservations.Added[^1].WithId(id);
    }

    [Fact]
    public void PathOnlyCountsTermsWithLimit() =>
        Assert.Equal([LimitedSlot], database.Reservations.Paths[PathId].CountingSlots);

    [Fact]
    public async Task PathReservationTakesPlacesOnPathAndItsLimitedTerms()
    {
        var result = await ReserveAsync();

        Assert.True(result.Succeeded);
        var reservation = Assert.Single(database.Reservations.Added);
        Assert.Equal((Anna, PathId, (int?)null, 2), (reservation.UserId, reservation.PathId!.Value, reservation.SlotId, reservation.Places));
        Assert.Equal((8, 18), (database.Reservations.PathFree[PathId], database.Reservations.FreePlaces[LimitedSlot]));
        Assert.Equal(ConsentContext.Reservation, Assert.Single(database.Consents.Added).Context);
        Assert.Equal(EmailKinds.ReservationConfirmed, Assert.Single(database.Emails.Queued).Subject);
    }

    [Fact]
    public async Task SecondPrivatePathReservationIsRejectedAndReturnsPlaces()
    {
        await ReservedAsync();

        Assert.Equal(AppErrors.PrivateReservationExists, (await ReserveAsync()).Error);
        Assert.Single(database.Reservations.Added);
        Assert.Equal((8, 18), (database.Reservations.PathFree[PathId], database.Reservations.FreePlaces[LimitedSlot]));
        Assert.Equal(ReservationKinds.Group, (await FormAsync())!.AllowedKinds);

        Assert.True((await ReserveAsync(details: new ReservationDetails(ReservationKind.Group, 3, 1, "SP 5", null, "klasa 6b"))).Succeeded);
        Assert.True((await ReserveAsync(Ben)).Succeeded);
    }

    [Fact]
    public async Task FormShowsSmallestFreeCountHoursAndOwnBookings()
    {
        await ReservedAsync();

        var form = await FormAsync();

        Assert.NotNull(form);
        Assert.Equal((ReserveBlocker.None, 10, 1), (form.Blocker, form.FreePlaces, form.MyActiveReservations));
        Assert.Equal((new TimeOnly(10, 0), new TimeOnly(12, 30), "Hol główny"), (form.StartTime, form.EndTime, form.MeetingPoint));
        Assert.Equal(0, (await FormAsync(Ben))!.MyActiveReservations);
    }

    [Fact]
    public async Task FormIsFullWhenAnyLimitedTermIsFull()
    {
        Path(PathMode.Limited, 10, taken: 20);

        var form = await FormAsync();

        Assert.Equal((ReserveBlocker.Full, 0), (form!.Blocker, form.FreePlaces));
    }

    [Fact]
    public async Task FormIsClosedAfterRegistration()
    {
        time.SetUtcNow(new DateTimeOffset(2030, 5, 20, 10, 30, 0, TimeSpan.Zero));

        Assert.Equal(ReserveBlocker.Closed, (await FormAsync())!.Blocker);
    }

    [Fact]
    public async Task FormBlocksCancelledPathAndBlockedAccount()
    {
        database.Paths.Stored[0].Cancel("Odwołana.");
        Assert.Equal(ReserveBlocker.NotReservable, (await FormAsync())!.Blocker);

        database.Accounts.Stored[Anna].Block("admin", isAdmin: false, anotherActiveAdminExists: true);
        Assert.Equal(ReserveBlocker.AccountBlocked, (await FormAsync())!.Blocker);
    }

    [Fact]
    public async Task PathOfUnpublishedEditionHasNoForm()
    {
        Assert.NotNull(await FormAsync());

        (await database.Editions.FindAsync(1))!.Unpublish(0);

        Assert.Null(await FormAsync());
    }

    [Fact]
    public async Task BlockedAccountCannotChangePathReservationButCanCancel()
    {
        var reservation = await ReservedAsync();
        database.Accounts.Stored[Anna].Block("admin", isAdmin: false, anotherActiveAdminExists: true);
        var change = new ChangePathReservation(database, signal, Access.As(Anna), time);

        Assert.Equal(
            DomainErrors.AccountBlocked,
            (await change.ExecuteAsync(new ChangePathReservationInput(7, new ReservationDetails(ReservationKind.Private, 1)))).Error);
        Assert.Equal((2, 8, 18), (reservation.Places, database.Reservations.PathFree[PathId], database.Reservations.FreePlaces[LimitedSlot]));

        Assert.True((await new CancelPathReservation(database, Emails, signal, Access.As(Anna), time).ExecuteAsync(7)).Succeeded);
        Assert.Equal((10, 20), (database.Reservations.PathFree[PathId], database.Reservations.FreePlaces[LimitedSlot]));
    }

    [Fact]
    public async Task UnpublishedPathHasNoForm()
    {
        Path(PathMode.Limited, 10).Unpublish();

        Assert.Null(await FormAsync());
    }

    [Fact]
    public async Task FullTermRejectsTheWholePath()
    {
        database.Reservations.FreePlaces[LimitedSlot] = 1;

        Assert.Equal(AppErrors.NoPlaces, (await ReserveAsync()).Error);

        Assert.Empty(database.Reservations.Added);
        Assert.Equal(10, database.Reservations.PathFree[PathId]);
    }

    [Fact]
    public async Task ExclusivePathTakesOnlyTheFirstBooking()
    {
        Path(PathMode.Exclusive, null);

        Assert.True((await ReserveAsync(Anna)).Succeeded);
        Assert.Equal(AppErrors.NoPlaces, (await ReserveAsync(Ben)).Error);
        Assert.Single(database.Reservations.Added);
    }

    [Fact]
    public async Task ConflictIsRetriedOnce()
    {
        database.ConflictingSaves = 1;
        Assert.True((await ReserveAsync()).Succeeded);
        Assert.Equal(2, database.Transactions);
        Assert.Single(database.Reservations.Added);
        Assert.Equal(8, database.Reservations.PathFree[PathId]);

        database.ConflictingSaves = 2;
        Assert.Equal(AppErrors.Concurrency, (await ReserveAsync(Ben)).Error);
        Assert.Equal(4, database.Transactions);
        Assert.Single(database.Reservations.Added);
        Assert.Equal((8, 18), (database.Reservations.PathFree[PathId], database.Reservations.FreePlaces[LimitedSlot]));
    }

    [Fact]
    public async Task OwnerChangesPathReservationUntilDeadline()
    {
        var reservation = await ReservedAsync();
        var change = new ChangePathReservation(database, signal, Access.As(Anna), time);

        Assert.True((await change.ExecuteAsync(new ChangePathReservationInput(7, new ReservationDetails(ReservationKind.Private, 3)))).Succeeded);
        Assert.Equal((7, 17), (database.Reservations.PathFree[PathId], database.Reservations.FreePlaces[LimitedSlot]));
        Assert.True((await change.ExecuteAsync(new ChangePathReservationInput(7, new ReservationDetails(ReservationKind.Private, 1)))).Succeeded);
        Assert.Equal((9, 19), (database.Reservations.PathFree[PathId], database.Reservations.FreePlaces[LimitedSlot]));
        Assert.Equal(2, signal.Signals);

        time.SetUtcNow(new DateTimeOffset(2030, 5, 20, 7, 0, 0, TimeSpan.Zero));
        Assert.Equal(DomainErrors.ChangeDeadlinePassed,
            (await change.ExecuteAsync(new ChangePathReservationInput(7, new ReservationDetails(ReservationKind.Private, 2)))).Error);
        Assert.Equal(1, reservation.Places);
    }

    [Fact]
    public async Task WithZeroDaysPathReservationChangesUntilFirstActivityStarts()
    {
        var reservation = await ReservedAsync();
        (await database.Editions.FindAsync(1))!.UpdateReservationSettings(0, 1);
        var change = new ChangePathReservation(database, signal, Access.As(Anna), time);
        var cancel = new CancelPathReservation(database, Emails, signal, Access.As(Anna), time);

        time.SetUtcNow(new DateTimeOffset(2030, 5, 20, 9, 30, 0, TimeSpan.Zero));
        Assert.True((await change.ExecuteAsync(new ChangePathReservationInput(7, new ReservationDetails(ReservationKind.Private, 1)))).Succeeded);

        time.SetUtcNow(new DateTimeOffset(2030, 5, 20, 10, 30, 0, TimeSpan.Zero));
        Assert.Equal(DomainErrors.ChangeDeadlinePassed,
            (await change.ExecuteAsync(new ChangePathReservationInput(7, new ReservationDetails(ReservationKind.Private, 2)))).Error);
        Assert.Equal(DomainErrors.ChangeDeadlinePassed, (await cancel.ExecuteAsync(7)).Error);
        Assert.True(reservation.IsActive);
    }

    [Fact]
    public async Task OwnerCancelsPathReservationAndPlacesReturn()
    {
        var reservation = await ReservedAsync();

        Assert.Equal(AppErrors.NotFound, (await new CancelPathReservation(database, Emails, signal, Access.As(Ben), time).ExecuteAsync(7)).Error);
        Assert.True((await new CancelPathReservation(database, Emails, signal, Access.As(Anna), time).ExecuteAsync(7)).Succeeded);

        Assert.Equal(ReservationStatus.CancelledByUser, reservation.Status);
        Assert.Equal((10, 20), (database.Reservations.PathFree[PathId], database.Reservations.FreePlaces[LimitedSlot]));
        Assert.Equal(EmailKinds.ReservationCancelled, Assert.Single(database.Emails.Queued).Subject);
        Assert.Equal(1, signal.Signals);
    }

    [Fact]
    public async Task CancelledPathCancelsItsReservationsWithTheMessage()
    {
        var first = await ReservedAsync(Anna, 7);
        var second = await ReservedAsync(Ben, 8);
        var guard = new AccessGuard(new FakeActor(new Actor("p-1", [BuiltInRoles.User, Planner], HasTwoFactor: false)), roles);

        Assert.True((await new CancelPath(database, roles, Emails, signal, guard, time).ExecuteAsync(PathId, "Za mało chętnych.")).Succeeded);

        Assert.All([first, second], r => Assert.Equal((ReservationStatus.CancelledByOrganizer, "Za mało chętnych."), (r.Status, r.CancellationNote)));
        Assert.Equal((10, 20), (database.Reservations.PathFree[PathId], database.Reservations.FreePlaces[LimitedSlot]));
        Assert.Equal(2, database.Emails.Queued.Count(e => e.Subject == EmailKinds.ReservationCancelledByOrganizer));
        Assert.Equal(PathStatus.Cancelled, database.Paths.Stored[0].Status);
        Assert.Equal(1, signal.Signals);
    }
}