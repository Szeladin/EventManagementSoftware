using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Schedule;
using UbbEvents.Application.Security;
using UbbEvents.Application.Tests.Accounts;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Audit;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Application.Tests.Schedule;

public sealed class ScheduleAccessTests
{
    private const string Planner = "Planista";
    private const int OfferId = 10;
    private const int EventId = 5;

    private readonly FakeDatabase database = new();
    private readonly FakeAccess roles = new();
    private readonly FakeScheduleQueries queries = new();
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2030, 3, 1, 10, 0, 0, TimeSpan.Zero));

    public ScheduleAccessTests()
    {
        roles.Roles.Add(RoleAccess.Create(BuiltInRoles.User, false, false, []));
        roles.Roles.Add(RoleAccess.Create(Planner, requiresTwoFactor: false, isScoped: true, [Permissions.PlanSchedule]));
    }

    private static Actor As(string userId, params string[] extra) => new(userId, [BuiltInRoles.User, .. extra], HasTwoFactor: false);

    private AccessGuard Guard(Actor actor) => new(new FakeActor(actor), roles);

    private GetSchedulePlan Plan(Actor actor) => new(queries, database, roles, Guard(actor), time);

    [Fact]
    public async Task ListNeedsPlanningPermissionAndLimitsPageSize()
    {
        var list = (Actor actor) => new ListOffersToPlan(queries, database, roles, Guard(actor))
            .ExecuteAsync(new ScheduleListFilter(), -5, 500);

        await Assert.ThrowsAsync<AccessDeniedException>(() => list(As("u-1")));
        await list(As("p-1", Planner));

        Assert.Equal((0, ListOffersToPlan.MaxPageSize), (queries.Skip, queries.Take));
    }

    [Fact]
    public async Task OptionsNeedPlanningPermission()
    {
        var options = (Actor actor) => new GetScheduleOptions(queries, database, roles, Guard(actor)).ExecuteAsync();

        await Assert.ThrowsAsync<AccessDeniedException>(() => options(As("u-1")));
        Assert.Empty(await options(As("p-1", Planner)));
    }

    [Fact]
    public async Task OfferOutsideScopeLooksLikeMissingAndIsNotRecorded()
    {
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent("p-1", 99));

        Assert.Null(await Plan(As("p-1", Planner)).ExecuteAsync(OfferId));
        Assert.Empty(database.AuditLog.Entries);
    }

    [Fact]
    public async Task OpeningPlanRecordsOneReadAndReloadDoesNot()
    {
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent("p-1", EventId));
        var useCase = Plan(As("p-1", Planner));

        await useCase.ExecuteAsync(OfferId);
        var reloaded = await useCase.ExecuteAsync(OfferId, recordRead: false);

        Assert.NotNull(reloaded);
        var entry = Assert.Single(database.AuditLog.Entries);
        Assert.Equal(AuditAction.ReadPersonalData, entry.Action);
    }

    private static SlotItem Item(int id, DateOnly day, bool cancelled = false, int reserved = 0, params string[] paths) => new(
        id, day, new TimeOnly(10, 0), new TimeOnly(11, 30), 1, "A016", "Budynek A", 20, 20, reserved, ReservationKinds.All,
        cancelled ? SlotStatus.Cancelled : SlotStatus.Active, null, 0, paths);

    [Fact]
    public async Task PlanSaysWhatCanBeDoneWithTerms()
    {
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent("p-1", EventId));
        var today = new DateOnly(2030, 3, 1);
        queries.Slots =
        [
            Item(1, today), Item(2, today, cancelled: true), Item(3, today.AddDays(-1), cancelled: true),
            Item(4, today.AddDays(1), reserved: 2), Item(5, today.AddDays(1), paths: "Ścieżka"),
        ];

        var plan = (await Plan(As("p-1", Planner)).ExecuteAsync(OfferId))!;

        Assert.Equal([2], plan.Slots.Where(s => s.CanRestore).Select(s => s.Id));
        Assert.Equal([1, 2, 3], plan.Slots.Where(s => s.CanRemove).Select(s => s.Id));
    }

    [Fact]
    public async Task PlanCountsActiveTermsAndCanFinishOnlyWhenSomeAreMissing()
    {
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent("p-1", EventId));
        var day = new DateOnly(2030, 5, 20);
        queries.Slots = [Item(1, day), Item(2, day, cancelled: true)];
        var plan = (await Plan(As("p-1", Planner)).ExecuteAsync(OfferId))!;

        Assert.Equal((1, 0, true, false), (plan.ActiveSlots, plan.MissingSlots, plan.IsComplete, plan.CanFinish));
        var missing = plan with { RequiredSlots = 3 };
        Assert.Equal((2, false, true), (missing.MissingSlots, missing.IsComplete, missing.CanFinish));
        Assert.False((missing with { Status = OfferStatus.Scheduled }).CanFinish);
        Assert.False((missing with { Slots = [Item(2, day, cancelled: true)] }).CanFinish);
    }

    [Fact]
    public async Task PlanComputesTheEndOnlyWithinTheDay()
    {
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent("p-1", EventId));
        var plan = (await Plan(As("p-1", Planner)).ExecuteAsync(OfferId))!;

        Assert.Equal(new TimeOnly(11, 30), plan.EndOf(new TimeOnly(10, 0)));
        Assert.Null(plan.EndOf(new TimeOnly(23, 0)));
        Assert.Null((plan with { DurationMinutes = null }).EndOf(new TimeOnly(10, 0)));
    }

    private sealed class FakeScheduleQueries : IScheduleQueries
    {
        public IReadOnlyList<SlotItem> Slots { get; set; } = [];

        public int Skip { get; private set; }

        public int Take { get; private set; }

        public Task<IReadOnlyList<ScheduleEventOption>> MainEventsAsync(MainEventAccess access, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ScheduleEventOption>>([]);

        public Task<ScheduleOfferPage> ListAsync(
            MainEventAccess access, ScheduleListFilter filter, int skip, int take, CancellationToken ct = default)
        {
            (Skip, Take) = (skip, take);
            return Task.FromResult(new ScheduleOfferPage([], 0));
        }

        public Task<IReadOnlyList<GridRow>> GridAsync(DateOnly day, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<GridRow>>([]);

        public Task<SchedulePlan?> GetAsync(int offerId, CancellationToken ct = default) =>
            Task.FromResult<SchedulePlan?>(new SchedulePlan(
                offerId, "Warsztat", OfferStatus.Accepted, new NamedOption(1, "Festiwal", null),
                new ScheduleEventOption(EventId, "Piknik", null, "Festiwal", null, new DateOnly(2030, 5, 20), new DateOnly(2030, 5, 22)),
                null, null, 90, 1, 20, null, ["Anna Nowak"], 1, Slots, []));
    }
}