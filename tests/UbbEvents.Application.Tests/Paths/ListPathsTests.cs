using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Paths;
using UbbEvents.Application.Schedule;
using UbbEvents.Application.Security;
using UbbEvents.Application.Tests.Accounts;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Tests.Paths;

public sealed class ListPathsTests
{
    private const string Planner = "Planowanie";
    private static readonly DateOnly Day = new(2030, 5, 20);

    private readonly FakeDatabase database = new();
    private readonly FakeAccess roles = new();
    private readonly Queries queries = new();

    public ListPathsTests()
    {
        roles.Roles.Add(RoleAccess.Create(BuiltInRoles.User, false, false, []));
        roles.Roles.Add(RoleAccess.Create(Planner, requiresTwoFactor: false, isScoped: false, [Permissions.PlanSchedule]));
    }

    private Task<PathList> ListAsync(int? mainEventId, DateOnly today)
    {
        var time = new FakeTimeProvider(new DateTimeOffset(today.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero));
        var guard = new AccessGuard(new FakeActor(new Actor("p-1", [BuiltInRoles.User, Planner], HasTwoFactor: false)), roles);
        return new ListPaths(queries, new Schedule(), database, roles, guard, time).ExecuteAsync(mainEventId);
    }

    [Fact]
    public async Task CurrentEventIsShownWhenNoneIsChosen()
    {
        var current = await ListAsync(null, Day.AddDays(3));
        var chosen = await ListAsync(1, Day.AddDays(3));
        var afterAll = await ListAsync(null, Day.AddDays(30));

        Assert.Equal((2, 1, 1), (current.MainEventId, chosen.MainEventId, afterAll.MainEventId));
        Assert.Equal([2, 1, 1], queries.AskedFor);
    }

    private sealed class Queries : IPathQueries
    {
        public List<int> AskedFor { get; } = [];

        public Task<IReadOnlyList<PathRow>> ListAsync(int mainEventId, CancellationToken ct = default)
        {
            AskedFor.Add(mainEventId);
            return Task.FromResult<IReadOnlyList<PathRow>>([]);
        }

        public Task<PathEditor?> EditorAsync(int pathId, CancellationToken ct = default) => Task.FromResult<PathEditor?>(null);

        public Task<IReadOnlyList<PathTermRow>> DayTermsAsync(int mainEventId, DateOnly day, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PathTermRow>>([]);
    }

    private sealed class Schedule : IScheduleQueries
    {
        private static readonly ScheduleEventOption[] Events =
        [
            new(1, "Piknik", null, "Festiwal", null, Day, Day.AddDays(2)),
            new(2, "Noc", null, "Festiwal", null, Day.AddDays(5), Day.AddDays(5)),
        ];

        public Task<IReadOnlyList<ScheduleEventOption>> MainEventsAsync(MainEventAccess access, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ScheduleEventOption>>([.. Events.Where(e => access.Covers(e.Id))]);

        public Task<ScheduleOfferPage> ListAsync(
            MainEventAccess access, ScheduleListFilter filter, int skip, int take, CancellationToken ct = default) =>
            Task.FromResult(new ScheduleOfferPage([], 0));

        public Task<SchedulePlan?> GetAsync(int offerId, CancellationToken ct = default) => Task.FromResult<SchedulePlan?>(null);

        public Task<IReadOnlyList<GridRow>> GridAsync(DateOnly day, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<GridRow>>([]);
    }
}
