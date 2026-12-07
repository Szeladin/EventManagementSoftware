using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Common;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Schedule;
using UbbEvents.Application.Security;
using UbbEvents.Application.Tests.Accounts;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Audit;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Application.Tests.Schedule;

public sealed class ScheduleExportTests
{
    private const string Planner = "Planista";

    private readonly FakeDatabase database = new();
    private readonly FakeAccess roles = new();
    private readonly FakeExportQueries queries = new();
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2030, 3, 1, 10, 0, 0, TimeSpan.Zero));

    public ScheduleExportTests()
    {
        roles.Roles.Add(RoleAccess.Create(BuiltInRoles.User, false, false, []));
        roles.Roles.Add(RoleAccess.Create(Planner, requiresTwoFactor: false, isScoped: true, [Permissions.PlanSchedule]));
    }

    private Task<IReadOnlyList<ScheduleExportRow>> ExportAsync(int? mainEventId, params string[] extraRoles)
    {
        var actor = new Actor("p-1", [BuiltInRoles.User, .. extraRoles], HasTwoFactor: false);
        return new ExportSchedule(queries, database, roles, new AccessGuard(new FakeActor(actor), roles), time).ExecuteAsync(mainEventId);
    }

    private static ScheduleExportRow Row(int? capacity, int reserved) => new(
        1, "Piknik", null, new DateOnly(2030, 5, 20), new TimeOnly(10, 0), new TimeOnly(11, 0), "Budynek A", "Sala 1", 10, "Warsztat",
        null, null, capacity, reserved, ReservationKinds.All, SlotStatus.Active, []);

    [Fact]
    public async Task ExportNeedsPlanningPermissionAndUsesScopeOfTheAccount()
    {
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent("p-1", 5));
        queries.Rows = [Row(10, 3)];

        await Assert.ThrowsAsync<AccessDeniedException>(() => ExportAsync(5));
        var rows = await ExportAsync(5, Planner);

        Assert.Single(rows);
        Assert.Equal(5, queries.MainEventId);
        Assert.Equal([5], queries.Access!.ScopedMainEvents);
        Assert.False(queries.Access.Everywhere);
        var entry = Assert.Single(database.AuditLog.Entries);
        Assert.Equal((AuditAction.Export, "p-1", "Slot"), (entry.Action, entry.UserId, entry.EntityType));
        Assert.Contains(entry.Changes!, c => c.Field == "Rows" && c.After == "1");
    }

    [Fact]
    public async Task WithoutTheJournalEntryThereIsNoExport()
    {
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent("p-1", 5));
        database.NextSave = Result.Fail(AppErrors.Concurrency);

        await Assert.ThrowsAsync<InvalidOperationException>(() => ExportAsync(5, Planner));
    }

    [Fact]
    public void FreePlacesAreEmptyWithoutLimitAndNeverNegative()
    {
        Assert.Equal<int?>([7, 0, null], [Row(10, 3).FreePlaces, Row(10, 12).FreePlaces, Row(null, 0).FreePlaces]);
    }

    private sealed class FakeExportQueries : IScheduleExportQueries
    {
        public IReadOnlyList<ScheduleExportRow> Rows { get; set; } = [];

        public MainEventAccess? Access { get; private set; }

        public int? MainEventId { get; private set; }

        public Task<IReadOnlyList<ScheduleExportRow>> ExportAsync(MainEventAccess access, int? mainEventId, CancellationToken ct = default)
        {
            (Access, MainEventId) = (access, mainEventId);
            return Task.FromResult(Rows);
        }
    }
}