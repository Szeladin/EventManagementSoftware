using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Common;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Reservations;
using UbbEvents.Application.Security;
using UbbEvents.Application.Tests.Accounts;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Audit;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Tests.Reservations;

public sealed class ReservationExportTests
{
    private const string Desk = "Obsługa rezerwacji";
    private const int EventId = 4;
    private const int OtherEventId = 9;
    private static readonly DateOnly Day = new(2030, 5, 20);

    private readonly FakeDatabase database = new();
    private readonly FakeAccess roles = new();
    private readonly FakeQueries queries = new();
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2030, 5, 20, 7, 0, 0, TimeSpan.Zero));

    public ReservationExportTests()
    {
        roles.Roles.Add(RoleAccess.Create(BuiltInRoles.User, false, false, []));
        roles.Roles.Add(RoleAccess.Create(Desk, requiresTwoFactor: false, isScoped: true, [Permissions.ManageReservations]));
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent("d-1", EventId));
    }

    private Task<ReservationExport?> ExportAsync(ReservationExportScope scope, int id, params string[] extraRoles)
    {
        var actor = new Actor("d-1", [BuiltInRoles.User, .. extraRoles], HasTwoFactor: false);
        return new ExportReservations(queries, queries, database, roles, new AccessGuard(new FakeActor(actor), roles), time)
            .ExecuteAsync(scope, id);
    }

    private static PanelReservationRow Booking(int id, ReservationStatus status) => new(
        id, "Ola Nowak", "ola@example.com", ReservationKind.Private, 2, 0, null, null, null, false, status, new DateTimeOffset(2030, 5, 20, 8, 0, 0, TimeSpan.Zero), null);

    [Fact]
    public async Task ExportNeedsReservationPermission() =>
        await Assert.ThrowsAsync<AccessDeniedException>(() => ExportAsync(ReservationExportScope.Term, 1));

    [Fact]
    public async Task WithoutTheJournalEntryThereIsNoExport()
    {
        database.NextSave = Result.Fail(AppErrors.Concurrency);

        await Assert.ThrowsAsync<InvalidOperationException>(() => ExportAsync(ReservationExportScope.Term, 50, Desk));
    }

    [Fact]
    public async Task TermExportHasCancelledBookingsAndIsRecordedAsPersonalData()
    {
        var export = await ExportAsync(ReservationExportScope.Term, 50, Desk);

        Assert.NotNull(export);
        Assert.Equal(("Druk 3D", 2), (export.NamePl, export.Rows));
        Assert.Empty(export.Paths);
        Assert.Contains(export.Terms[0].Reservations, r => r.Status == ReservationStatus.CancelledByUser);
        var entry = Assert.Single(database.AuditLog.Entries);
        Assert.Equal((AuditAction.Export, "Reservation"), (entry.Action, entry.EntityType));
        Assert.Contains(entry.Changes!, c => c.Field == "Scope" && c.After == "Term");
        Assert.Contains(entry.Changes!, c => c.Field == "PersonalData");
    }

    [Fact]
    public async Task PathAndEventExportsUseTheirOwnSources()
    {
        var path = await ExportAsync(ReservationExportScope.Path, 30, Desk);
        var mainEvent = await ExportAsync(ReservationExportScope.MainEvent, EventId, Desk);

        Assert.Equal(("Ścieżka druku", 1), (path!.NamePl, path.Rows));
        Assert.Empty(path.Terms);
        Assert.Equal(("Piknik", EventId), (mainEvent!.NamePl, queries.EventAskedFor));
        Assert.Equal(2, database.AuditLog.Entries.Count);
    }

    [Fact]
    public async Task ExportOutsideScopeLooksLikeMissingAndIsNotRecorded()
    {
        queries.TermEvent = OtherEventId;

        Assert.Null(await ExportAsync(ReservationExportScope.Term, 50, Desk));
        Assert.Null(await ExportAsync(ReservationExportScope.Path, 30, Desk));
        Assert.Null(await ExportAsync(ReservationExportScope.MainEvent, OtherEventId, Desk));
        Assert.Empty(database.AuditLog.Entries);
    }

    private sealed class FakeQueries : IReservationQueries, IReservationExportQueries
    {
        private static readonly PanelTermRow Term = new(
            50, 1, "Druk 3D", Day, new TimeOnly(10, 0), new TimeOnly(11, 30), "A, sala 016", 10, 2, ReservationKinds.All, false, 1);

        private static readonly PanelPathRow PathRow = new(
            30, "Ścieżka druku", null, Day, new TimeOnly(10, 0), new TimeOnly(11, 30), PathMode.Limited, 10, 2, false, 1);

        public int TermEvent { get; set; } = EventId;

        public int? EventAskedFor { get; private set; }

        public Task<ReservationExport?> EventAsync(int mainEventId, CancellationToken ct = default)
        {
            EventAskedFor = mainEventId;
            return Task.FromResult<ReservationExport?>(new ReservationExport("Piknik", null, [new(Term, [Booking(1, ReservationStatus.Confirmed)])], []));
        }

        public Task<PanelTerm?> TermAsync(int slotId, CancellationToken ct = default) =>
            Task.FromResult<PanelTerm?>(new PanelTerm(
                Term, TermEvent, [Booking(1, ReservationStatus.Confirmed), Booking(2, ReservationStatus.CancelledByUser)], []));

        public Task<PanelPath?> PathAsync(int pathId, CancellationToken ct = default) =>
            Task.FromResult<PanelPath?>(new PanelPath(PathRow, TermEvent, "Hol", [], [Booking(3, ReservationStatus.Confirmed)]));

        public Task<IReadOnlyList<MyReservationRow>> MineAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<MyReservationRow>>([]);

        public Task<IReadOnlyList<MyWaitlistRow>> MyWaitlistAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<MyWaitlistRow>>([]);

        public Task<IReadOnlyList<PanelTermRow>> TermsAsync(int mainEventId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PanelTermRow>>([]);

        public Task<IReadOnlyList<PanelPathRow>> PathsAsync(int mainEventId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PanelPathRow>>([]);
    }
}