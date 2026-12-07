using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Schedule;
using UbbEvents.Application.Security;
using UbbEvents.Application.Tests.Accounts;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Tests.Schedule;

public sealed class ScheduleGridTests
{
    private const string Planner = "Planista";
    private static readonly DateOnly Day = new(2030, 5, 20);

    private readonly FakeDatabase database = new();
    private readonly FakeAccess roles = new();
    private readonly FakeGridQueries queries = new();

    public ScheduleGridTests()
    {
        roles.Roles.Add(RoleAccess.Create(BuiltInRoles.User, false, false, []));
        roles.Roles.Add(RoleAccess.Create(Planner, requiresTwoFactor: false, isScoped: true, [Permissions.PlanSchedule]));
    }

    private Task<ScheduleGrid> GridAsync(params string[] extraRoles)
    {
        var actor = new Actor("p-1", [BuiltInRoles.User, .. extraRoles], HasTwoFactor: false);
        return new GetScheduleGrid(queries, database, roles, new AccessGuard(new FakeActor(actor), roles)).ExecuteAsync(Day);
    }

    private static GridRow Row(int slotId, int mainEventId, int locationId, string room, string? building, int? capacity = 10, int? roomCapacity = null) =>
        new(slotId, slotId * 10, mainEventId, "Zajęcia", new TimeOnly(10, 0), new TimeOnly(11, 0), capacity, locationId, room, building, roomCapacity);

    [Fact]
    public async Task GridNeedsPlanningPermission() =>
        await Assert.ThrowsAsync<AccessDeniedException>(() => GridAsync());

    [Fact]
    public async Task OnlyTermsFromScopeCanBeOpened()
    {
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent("p-1", 5));
        queries.Rows = [Row(1, 5, 1, "A", "Budynek"), Row(2, 6, 1, "A", "Budynek")];

        var grid = await GridAsync(Planner);

        var slots = Assert.Single(grid.Rooms).Slots;
        Assert.True(slots.Single(s => s.SlotId == 1).CanOpen);
        Assert.False(slots.Single(s => s.SlotId == 2).CanOpen);
    }

    [Fact]
    public async Task TermsOutsideScopeShowOnlyRoomAndHours()
    {
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent("p-1", 5));
        queries.Rows = [Row(1, 5, 1, "A", "Budynek", roomCapacity: 10), Row(2, 6, 1, "A", "Budynek", capacity: 20, roomCapacity: 10)];

        var slots = Assert.Single((await GridAsync(Planner)).Rooms).Slots;

        Assert.Equal(new GridSlot(1, 10, 5, "Zajęcia", new TimeOnly(10, 0), new TimeOnly(11, 0), 10, false), slots[0]);
        Assert.Equal(new GridSlot(2, null, 6, null, new TimeOnly(10, 0), new TimeOnly(11, 0), null, false), slots[1]);
    }

    [Fact]
    public async Task LimitAboveRoomCapacityIsMarked()
    {
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent("p-1", 5));
        queries.Rows = [Row(1, 5, 1, "A", "Budynek", capacity: 20, roomCapacity: 10), Row(2, 5, 2, "B", "Budynek", capacity: 10, roomCapacity: 10), Row(3, 5, 3, "C", "Budynek", capacity: 20)];

        var grid = await GridAsync(Planner);

        Assert.Equal([true, false, false], grid.Rooms.Select(r => r.Slots[0].ExceedsRoom));
    }

    [Fact]
    public async Task TemporaryPlacesComeAfterBuildings()
    {
        queries.Rows = [Row(1, 5, 1, "Namiot", null), Row(2, 5, 2, "B", "Budynek"), Row(3, 5, 3, "A", "Budynek")];

        var grid = await GridAsync(Planner);

        Assert.Equal(["A", "B", "Namiot"], grid.Rooms.Select(r => r.Name));
    }

    [Fact]
    public async Task WithoutTheJournalEntryThereIsNoPlan()
    {
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent("p-1", 5));
        queries.Plan = new SchedulePlan(
            10, "Zajęcia", OfferStatus.Accepted, new NamedOption(1, "Festiwal", null),
            new ScheduleEventOption(5, "Piknik", null, "Festiwal", null, Day, Day), null, null, 60, 1, 10, null, ["Anna Nowak"], 1, [], []);
        var actor = new Actor("p-1", [BuiltInRoles.User, Planner], HasTwoFactor: false);
        var read = new GetSchedulePlan(queries, database, roles, new AccessGuard(new FakeActor(actor), roles), TimeProvider.System);

        Assert.NotNull(await read.ExecuteAsync(10));
        Assert.Single(database.AuditLog.Entries);

        database.NextSave = Result.Fail(AppErrors.Concurrency);
        await Assert.ThrowsAsync<InvalidOperationException>(() => read.ExecuteAsync(10));
        Assert.NotNull(await read.ExecuteAsync(10, recordRead: false));
    }

    private sealed class FakeGridQueries : IScheduleQueries
    {
        public IReadOnlyList<GridRow> Rows { get; set; } = [];

        public Task<IReadOnlyList<GridRow>> GridAsync(DateOnly day, CancellationToken ct = default) => Task.FromResult(Rows);

        public Task<IReadOnlyList<ScheduleEventOption>> MainEventsAsync(MainEventAccess access, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ScheduleEventOption>>([]);

        public Task<ScheduleOfferPage> ListAsync(
            MainEventAccess access, ScheduleListFilter filter, int skip, int take, CancellationToken ct = default) =>
            Task.FromResult(new ScheduleOfferPage([], 0));

        public SchedulePlan? Plan { get; set; }

        public Task<SchedulePlan?> GetAsync(int offerId, CancellationToken ct = default) => Task.FromResult(Plan);
    }
}