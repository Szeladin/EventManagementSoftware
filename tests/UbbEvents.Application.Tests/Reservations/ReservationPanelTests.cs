using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Reservations;
using UbbEvents.Application.Schedule;
using UbbEvents.Application.Security;
using UbbEvents.Application.Tests.Accounts;
using UbbEvents.Application.Tests.Offers;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Application.Tests.Reservations;

public sealed class ReservationPanelTests
{
    private const string Desk = "Obsługa rezerwacji";
    private const string Owner = "u1";
    private const int SlotId = 50;
    private const int PathId = 30;
    private const int EventId = 4;
    private const int OtherEventId = 9;
    private static readonly DateOnly Day = new(2030, 5, 20);

    private readonly FakeTimeProvider time = new(new DateTimeOffset(2030, 5, 20, 7, 0, 0, TimeSpan.Zero));
    private readonly FakeDatabase database = new();
    private readonly FakeAccess roles = new();
    private readonly FakeIdentity identity = new();
    private readonly Composer composer = new();
    private readonly Queries queries = new();
    private readonly Schedule schedule = new();
    private readonly FakeWaitlistSignal signal = new();
    private readonly Reservation reservation;
    private readonly Reservation pathReservation;
    private readonly EducationPath path;

    public ReservationPanelTests()
    {
        roles.Roles.Add(RoleAccess.Create(BuiltInRoles.User, false, false, []));
        roles.Roles.Add(RoleAccess.Create(Desk, requiresTwoFactor: false, isScoped: true, [Permissions.ManageReservations]));
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent("d-1", EventId));

        var edition = Edition.Create("Festiwal Nauki", null, null, null, Day, Day.AddDays(2)).WithId(1);
        var mainEvent = edition.AddMainEvent("Piknik", null, null, null, Day, Day.AddDays(2)).WithId(EventId);
        var type = (ActivityType)DictionaryEntry.Create(DictionaryKind.ActivityType, "Warsztat", null, 1).WithId(3);
        var content = new OfferContent(EventId, 3, null, 8, 9, "Druk 3D", "Opis.", 90, 1, 10, null, null);
        var offer = Offer.Create("author", content, type, [new OfferLeaderData(null, "Anna", "Nowak", "anna@example.com")], [], time.GetUtcNow());
        offer.Submit(type, "author", time.GetUtcNow());
        offer.Decide(OfferDecision.Accept, null, "d-1", time.GetUtcNow());
        var slot = Slot.Plan(offer, mainEvent, new SlotTerm(Day, new TimeOnly(10, 0), null, 7, 10)).WithId(SlotId);
        database.Reservations.Slots[SlotId] = new SlotToReserve(slot, EventId, "Druk 3D", "A, sala 016");
        database.Reservations.FreePlaces[SlotId] = 8;

        reservation = Reservation.Create(Owner, slot, new ReservationDetails(ReservationKind.Private, 2), time.GetUtcNow()).WithId(7);
        database.Reservations.Added.Add(reservation);
        identity.Add(Owner);

        PathTerm[] terms = [PathTerm.From(slot, EventId)];
        var details = new PathDetails("Ścieżka druku", null, null, null, Day, "Hol", null, PathMode.Limited, 10, ReservationKinds.All);
        path = EducationPath.Create(mainEvent, details, terms).WithId(PathId);
        path.Publish();
        database.Reservations.Paths[PathId] = new PathToReserve(path, terms);
        database.Reservations.PathFree[PathId] = 8;
        pathReservation = Reservation.Create(Owner, path, new ReservationDetails(ReservationKind.Private, 2), time.GetUtcNow()).WithId(8);
        database.Reservations.Added.Add(pathReservation);
    }

    private static Actor As(string userId, params string[] extra) => new(userId, [BuiltInRoles.User, .. extra], HasTwoFactor: false);

    private AccessGuard Guard(Actor actor) => new(new FakeActor(actor), roles);

    private ReservationEmails Emails => new(identity, composer, new FakeReservationLinks());

    private Task<Result> ChangeAsync(int participants, string? note = null, string desk = "d-1", int id = 7) =>
        new ChangeReservationCounts(database, roles, Emails, signal, Guard(As(desk, Desk)), time).ExecuteAsync(new ChangeCountsInput(id, participants, 0, note));

    private Task<Result> CancelAsync(string? note, string desk = "d-1", int id = 7) =>
        new CancelReservationByOrganizer(database, roles, Emails, signal, Guard(As(desk, Desk)), time).ExecuteAsync(new OrganizerCancelInput(id, note));

    [Fact]
    public async Task PanelNeedsReservationPermission()
    {
        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            new ListReservationTerms(queries, schedule, database, roles, Guard(As("u-2")), time).ExecuteAsync(null));
        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            new ChangeReservationCounts(database, roles, Emails, signal, Guard(As("u-2")), time).ExecuteAsync(new ChangeCountsInput(7, 3, 0, null)));
    }

    [Fact]
    public async Task PanelShowsEventsFromScopeAndTermsOfChosenEvent()
    {
        var panel = await new ListReservationTerms(queries, schedule, database, roles, Guard(As("d-1", Desk)), time).ExecuteAsync(OtherEventId);

        Assert.Equal([EventId], panel.Events.Select(e => e.Id));
        Assert.Equal(EventId, panel.MainEventId);
        Assert.Equal([SlotId], panel.Terms.Select(t => t.SlotId));
        Assert.Equal([PathId], panel.Paths.Select(p => p.PathId));
        Assert.Equal(EventId, queries.TermsAskedFor);
    }

    [Fact]
    public async Task PanelOpensTheChosenEventWhenItIsInScope()
    {
        database.Scopes.Store(3, CoordinatorScope.ForMainEvent("d-1", OtherEventId));

        var panel = await new ListReservationTerms(queries, schedule, database, roles, Guard(As("d-1", Desk)), time).ExecuteAsync(OtherEventId);

        Assert.Equal([EventId, OtherEventId], panel.Events.Select(e => e.Id));
        Assert.Equal(OtherEventId, panel.MainEventId);
        Assert.Equal(OtherEventId, queries.TermsAskedFor);
    }

    [Fact]
    public async Task PanelOpensTheCurrentEventWhenNoneIsChosen()
    {
        database.Scopes.Store(3, CoordinatorScope.ForMainEvent("d-1", OtherEventId));
        time.Advance(TimeSpan.FromDays(3));

        var panel = await new ListReservationTerms(queries, schedule, database, roles, Guard(As("d-1", Desk)), time).ExecuteAsync(null);

        Assert.Equal(OtherEventId, panel.MainEventId);
        Assert.Equal(OtherEventId, queries.TermsAskedFor);
    }

    [Fact]
    public async Task TermOutsideScopeLooksMissing()
    {
        var get = new GetReservationTerm(queries, database, roles, Guard(As("d-1", Desk)));

        Assert.NotNull(await get.ExecuteAsync(SlotId));
        queries.TermEvent = OtherEventId;
        Assert.Null(await get.ExecuteAsync(SlotId));
    }

    [Fact]
    public async Task PathOutsideScopeLooksMissing()
    {
        var get = new GetReservationPath(queries, database, roles, Guard(As("d-1", Desk)));

        Assert.NotNull(await get.ExecuteAsync(PathId));
        queries.TermEvent = OtherEventId;
        Assert.Null(await get.ExecuteAsync(PathId));
    }

    [Fact]
    public async Task OrganizerChangesPathCountsOnThePathAndItsTerms()
    {
        Assert.True((await ChangeAsync(4, note: "Dostawiliśmy krzesła.", id: 8)).Succeeded);

        Assert.Equal((4, 6, 6), (pathReservation.Places, database.Reservations.PathFree[PathId], database.Reservations.FreePlaces[SlotId]));
        var request = Assert.Single(composer.Requests);
        Assert.Equal((EmailKinds.ReservationChanged, "Ścieżka druku", 4), (request.Kind, request.Reservation!.Title, request.Reservation.Places));

        Assert.True((await ChangeAsync(1, id: 8)).Succeeded);
        Assert.Equal((9, 9), (database.Reservations.PathFree[PathId], database.Reservations.FreePlaces[SlotId]));
        Assert.Equal(2, signal.Signals);
    }

    [Fact]
    public async Task PathChangeWithoutPlacesIsRejected()
    {
        database.Reservations.PathFree[PathId] = 1;

        Assert.Equal(AppErrors.NoPlaces, (await ChangeAsync(4, id: 8)).Error);
        Assert.Equal(8, database.Reservations.FreePlaces[SlotId]);
        Assert.Empty(composer.Requests);
    }

    [Fact]
    public async Task OrganizerCancelsPathReservationAndPlacesReturn()
    {
        Assert.True((await CancelAsync("Grupa się nie zmieści.", id: 8)).Succeeded);

        Assert.Equal((ReservationStatus.CancelledByOrganizer, "Grupa się nie zmieści."), (pathReservation.Status, pathReservation.CancellationNote));
        Assert.Equal((10, 10), (database.Reservations.PathFree[PathId], database.Reservations.FreePlaces[SlotId]));
        var request = Assert.Single(composer.Requests);
        Assert.Equal((EmailKinds.ReservationCancelledByOrganizer, "Ścieżka druku"), (request.Kind, request.Reservation!.Title));
    }

    [Fact]
    public async Task CancelledPathBlocksCountChanges()
    {
        path.Cancel("Odwołana.");

        Assert.Equal(DomainErrors.PathCancelled, (await ChangeAsync(3, id: 8)).Error);
        Assert.Equal(2, pathReservation.Places);
    }

    [Fact]
    public async Task PathReservationOutsideScopeIsNotFound()
    {
        database.Scopes.Store(2, CoordinatorScope.ForMainEvent("d-2", OtherEventId));

        Assert.Equal(AppErrors.NotFound, (await ChangeAsync(3, desk: "d-2", id: 8)).Error);
        Assert.Equal(AppErrors.NotFound, (await CancelAsync(null, desk: "d-2", id: 8)).Error);
        Assert.True(pathReservation.IsActive);
    }

    [Fact]
    public async Task OrganizerChangesCountsAfterDeadlineAndTellsTheOwner()
    {
        var result = await ChangeAsync(4, note: "Dostawiliśmy krzesła.");

        Assert.True(result.Succeeded);
        Assert.Equal(4, reservation.Places);
        Assert.Equal(6, database.Reservations.FreePlaces[SlotId]);
        var request = Assert.Single(composer.Requests);
        Assert.Equal((EmailKinds.ReservationChanged, "Dostawiliśmy krzesła.", 4), (request.Kind, request.Quote, request.Reservation!.Places));
        Assert.Single(database.Emails.Queued);
    }

    [Fact]
    public async Task FewerPeopleReturnPlaces()
    {
        Assert.True((await ChangeAsync(1)).Succeeded);

        Assert.Equal(9, database.Reservations.FreePlaces[SlotId]);
        Assert.Equal(1, signal.Signals);
    }

    [Fact]
    public async Task SameCountChangesNothing()
    {
        Assert.True((await ChangeAsync(2)).Succeeded);

        Assert.Empty(composer.Requests);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task ChangeWithoutPlacesIsRejected()
    {
        database.Reservations.FreePlaces[SlotId] = 1;

        Assert.Equal(AppErrors.NoPlaces, (await ChangeAsync(5)).Error);
        Assert.Empty(composer.Requests);
    }

    [Fact]
    public async Task ReservationOutsideScopeIsNotFound()
    {
        database.Scopes.Store(2, CoordinatorScope.ForMainEvent("d-2", OtherEventId));

        Assert.Equal(AppErrors.NotFound, (await ChangeAsync(3, desk: "d-2")).Error);
        Assert.Equal(AppErrors.NotFound, (await CancelAsync(null, desk: "d-2")).Error);
        Assert.True(reservation.IsActive);
    }

    [Fact]
    public async Task OrganizerCancelsWithMessageAndPlacesReturn()
    {
        var result = await CancelAsync("Prowadzący zachorował.");

        Assert.True(result.Succeeded);
        Assert.Equal((ReservationStatus.CancelledByOrganizer, "Prowadzący zachorował."), (reservation.Status, reservation.CancellationNote));
        Assert.Equal(10, database.Reservations.FreePlaces[SlotId]);
        var request = Assert.Single(composer.Requests);
        Assert.Equal((EmailKinds.ReservationCancelledByOrganizer, "Prowadzący zachorował."), (request.Kind, request.Quote));
        Assert.Equal(1, signal.Signals);
    }

    [Fact]
    public async Task ReservationOnCancelledTermIsCancelledWithoutReturningPlaces()
    {
        database.Reservations.Slots[SlotId].Slot.Cancel("Prowadzący zachorował.");

        Assert.Equal(DomainErrors.SlotCancelled, (await ChangeAsync(1)).Error);
        Assert.Equal(2, reservation.Places);
        Assert.True((await CancelAsync(null)).Succeeded);
        Assert.Equal(ReservationStatus.CancelledByOrganizer, reservation.Status);
        Assert.Equal(8, database.Reservations.FreePlaces[SlotId]);
    }

    [Fact]
    public async Task TooLongMessageChangesNothing()
    {
        var note = new string('a', Slot.CancellationMessageMaxLength + 1);

        Assert.Equal(DomainErrors.TextTooLong, (await ChangeAsync(3, note)).Error);
        Assert.Equal(DomainErrors.TextTooLong, (await CancelAsync(note)).Error);
        Assert.True(reservation.IsActive);
        Assert.Equal(8, database.Reservations.FreePlaces[SlotId]);
        Assert.Equal(0, signal.Signals);
    }

    [Fact]
    public async Task ReservationWithoutPersonIsCancelledWithoutEmail()
    {
        reservation.Detach();

        Assert.True((await CancelAsync(null)).Succeeded);

        Assert.Empty(composer.Requests);
        Assert.Equal(10, database.Reservations.FreePlaces[SlotId]);
    }

    private sealed class Composer : IEmailComposer
    {
        public List<EmailRequest> Requests { get; } = [];

        public Task<EmailMessage> ComposeAsync(EmailRequest request, CancellationToken ct = default)
        {
            Requests.Add(request);
            return Task.FromResult(new EmailMessage(request.Recipient.Email, null, request.Kind, "", ""));
        }
    }

    private sealed class Schedule : IScheduleQueries
    {
        private static readonly ScheduleEventOption[] Events =
        [
            new(EventId, "Piknik", null, "Festiwal", null, Day, Day.AddDays(2)),
            new(OtherEventId, "Noc", null, "Festiwal", null, Day.AddDays(5), Day.AddDays(5)),
        ];

        public Task<IReadOnlyList<ScheduleEventOption>> MainEventsAsync(MainEventAccess access, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ScheduleEventOption>>([.. Events.Where(e => access.Covers(e.Id))]);

        public Task<ScheduleOfferPage> ListAsync(
            MainEventAccess access, ScheduleListFilter filter, int skip, int take, CancellationToken ct = default) =>
            Task.FromResult(new ScheduleOfferPage([], 0));

        public Task<IReadOnlyList<GridRow>> GridAsync(DateOnly day, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<GridRow>>([]);

        public Task<SchedulePlan?> GetAsync(int offerId, CancellationToken ct = default) => Task.FromResult<SchedulePlan?>(null);
    }

    private sealed class Queries : IReservationQueries
    {
        private static readonly PanelTermRow Term = new(
            SlotId, 1, "Druk 3D", Day, new TimeOnly(10, 0), new TimeOnly(11, 30), "A, sala 016", 10, 2, ReservationKinds.All, false, 1);

        private static readonly PanelPathRow PathRow = new(
            PathId, "Ścieżka druku", null, Day, new TimeOnly(10, 0), new TimeOnly(11, 30), PathMode.Limited, 10, 2, false, 1);

        public int? TermsAskedFor { get; private set; }

        public int TermEvent { get; set; } = EventId;

        public Task<IReadOnlyList<MyReservationRow>> MineAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<MyReservationRow>>([]);

        public Task<IReadOnlyList<PanelTermRow>> TermsAsync(int mainEventId, CancellationToken ct = default)
        {
            TermsAskedFor = mainEventId;
            return Task.FromResult<IReadOnlyList<PanelTermRow>>([Term]);
        }

        public Task<PanelTerm?> TermAsync(int slotId, CancellationToken ct = default) =>
            Task.FromResult<PanelTerm?>(new PanelTerm(Term, TermEvent, [], []));

        public Task<IReadOnlyList<PanelPathRow>> PathsAsync(int mainEventId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PanelPathRow>>([PathRow]);

        public Task<PanelPath?> PathAsync(int pathId, CancellationToken ct = default) =>
            Task.FromResult<PanelPath?>(new PanelPath(PathRow, TermEvent, "Hol", [], []));

        public Task<IReadOnlyList<MyWaitlistRow>> MyWaitlistAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<MyWaitlistRow>>([]);
    }
}