using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Programme;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Tests.Programme;

public sealed class GetProgramTests
{
    private static readonly DateOnly First = new(2030, 5, 20);
    private static readonly DateOnly Second = new(2030, 5, 21);

    private readonly FakeProgramQueries queries = new();
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2030, 3, 1, 10, 0, 0, TimeSpan.Zero));

    private static ProgramTerm Term(
        int slotId, int offerId = 1, int mainEventId = 5, DateOnly? day = null, int? capacity = 20, int reserved = 0,
        ReservationKinds kinds = ReservationKinds.All, bool cancelled = false, bool inPath = false, string title = "Druk 3D",
        string room = "L-101", string? building = "Budynek L", int? unit = 7, int? field = 8, int? type = 3, int? group = 9) =>
        new(slotId, offerId, mainEventId, title, day ?? First, new TimeOnly(10, 0), new TimeOnly(11, 0), room, building, capacity, reserved,
            kinds, cancelled, inPath, type, "Warsztat", null, unit, "Wydział", null, group, "Szkoły", null, field, null);

    private static ProgramSource Source(params ProgramTerm[] terms) => new(
        new NamedOption(1, "Festiwal", null),
        [new ProgramEvent(5, "Piknik", null, Guid.NewGuid()), new ProgramEvent(6, "Noc", null, null)],
        null, null, First, Second, Guid.NewGuid(), TimeWindowState.Open, First, Second,
        [new NamedOption(7, "Wydział", null), new NamedOption(70, "Inny", null)],
        [new NamedOption(8, "Nauki", null)],
        [new NamedOption(3, "Warsztat", null), new NamedOption(30, "Pokaz", null)],
        [new NamedOption(9, "Szkoły", null)],
        terms,
        []);

    private async Task<ProgramPage> PageAsync(ProgramFilter filter, params ProgramTerm[] terms)
    {
        queries.Source = Source(terms);
        return (await new GetProgram(queries, time).ExecuteAsync(1, filter))!;
    }

    [Fact]
    public async Task PathsFollowEventDayAndSearch()
    {
        ProgramPath Path(int id, int mainEventId, DateOnly day, string name) => new(
            id, mainEventId, name, null, null, null, day, "Hol główny", null, PathMode.Exclusive, ReservationKinds.Group, null, null, null, 1, null, name.StartsWith("Chemia", StringComparison.Ordinal) ? [1] : []);
        queries.Source = Source(Term(1)) with
        {
            Paths = [Path(1, 5, First, "Chemia dla klas 7"), Path(2, 5, Second, "Fizyka"), Path(3, 6, First, "Noc chemii")],
        };
        var get = new GetProgram(queries, time);

        Assert.Empty((await get.ExecuteAsync(1, new ProgramFilter(TargetGroupId: 999)))!.Paths);
        Assert.Equal([1, 2], (await get.ExecuteAsync(1, new ProgramFilter(MainEventId: 5)))!.Paths.Select(p => p.Id));
        Assert.Equal([1, 3], (await get.ExecuteAsync(1, new ProgramFilter(Day: First)))!.Paths.Select(p => p.Id));
        Assert.Equal([1, 3], (await get.ExecuteAsync(1, new ProgramFilter(Search: "chemi")))!.Paths.Select(p => p.Id));
        Assert.Equal([1, 2, 3], (await get.ExecuteAsync(1, new ProgramFilter(Search: "hol")))!.Paths.Select(p => p.Id));
    }

    [Fact]
    public async Task PathsShowWhenTheirActivitiesMatch()
    {
        ProgramPath Path(int id, int? free, ReservationKinds kinds, params int[] slots) => new(
            id, 5, "Ścieżka " + id, null, null, null, First, null, null, PathMode.Limited, kinds, free, null, null, slots.Length, null, slots);
        queries.Source = Source(Term(1), Term(2, type: 30, title: "Pokaz robotów"), Term(3, type: 30, group: 90, cancelled: true)) with
        {
            Paths =
            [
                Path(1, 5, ReservationKinds.All, 1), Path(2, 0, ReservationKinds.All, 2),
                Path(3, null, ReservationKinds.None, 1, 3), Path(4, null, ReservationKinds.Group, 3),
            ],
        };
        var get = new GetProgram(queries, time);

        async Task<IEnumerable<int>> ShownAsync(ProgramFilter filter) => (await get.ExecuteAsync(1, filter))!.Paths.Select(p => p.Id);

        Assert.Equal([1, 2, 3, 4], await ShownAsync(new ProgramFilter()));
        Assert.Equal([1, 3], await ShownAsync(new ProgramFilter(ActivityTypeId: 3)));
        Assert.Equal([2], await ShownAsync(new ProgramFilter(ActivityTypeId: 30)));
        Assert.Empty(await ShownAsync(new ProgramFilter(TargetGroupId: 90)));
        Assert.Equal([2], await ShownAsync(new ProgramFilter(Search: "robot")));
        Assert.Equal([1, 4], await ShownAsync(new ProgramFilter(Scope: ProgramScope.FreePlaces)));
        Assert.Empty(await ShownAsync(new ProgramFilter(Scope: ProgramScope.OpenAccess)));
    }

    private async Task<List<TermBooking>> BookingAsync(DateTimeOffset now, TimeWindowState registration, params ProgramTerm[] terms)
    {
        queries.Activity = new ProgramActivity(
            1, "Druk 3D", null, new NamedOption(1, "Festiwal", null), new NamedOption(5, "Piknik", null), null, null, null, null, [], null,
            true, registration, First, Second, terms, new Dictionary<int, int>(), new Dictionary<int, IReadOnlyList<NamedOption>>());
        return [.. (await new GetProgramActivity(queries, new FakeTimeProvider(now)).ExecuteAsync(1))!.Terms.Select(t => t.Booking)];
    }

    [Fact]
    public async Task ActivityTermCanBeBookedUntilItStarts()
    {
        var beforeStart = new DateTimeOffset(2030, 5, 20, 9, 59, 0, TimeSpan.Zero);
        ProgramTerm[] terms =
        [
            Term(1), Term(2, capacity: 5, reserved: 5), Term(3, capacity: null), Term(4, cancelled: true),
            Term(5, kinds: ReservationKinds.None, inPath: true),
        ];

        Assert.Equal(
            [TermBooking.Reserve, TermBooking.Waitlist, TermBooking.None, TermBooking.None, TermBooking.None],
            await BookingAsync(beforeStart, TimeWindowState.Open, terms));
        Assert.All(await BookingAsync(beforeStart, TimeWindowState.Closed, terms), b => Assert.Equal(TermBooking.None, b));
        Assert.Equal(
            [TermBooking.None, TermBooking.Reserve],
            await BookingAsync(beforeStart.AddMinutes(1), TimeWindowState.Open, Term(1), Term(2, day: Second)));
        queries.Activity = null;
        Assert.Null(await new GetProgramActivity(queries, time).ExecuteAsync(1));
    }

    private async Task<bool> PathBookingAsync(
        DateTimeOffset now, TimeWindowState registration = TimeWindowState.Open, ReservationKinds kinds = ReservationKinds.All,
        int? free = null, bool withTerms = true)
    {
        var path = new ProgramPath(
            1, 5, "Ścieżka", null, null, null, First, null, null, PathMode.Limited, kinds, free,
            withTerms ? new TimeOnly(10, 0) : null, withTerms ? new TimeOnly(12, 0) : null, 2, null, []);
        queries.PathPage = new ProgramPathPage(
            path, new NamedOption(1, "Festiwal", null), new NamedOption(5, "Piknik", null), true, registration, First, Second, []);
        return (await new GetProgramPath(queries, new FakeTimeProvider(now)).ExecuteAsync(1))!.CanReserve;
    }

    [Fact]
    public async Task PathCanBeBookedUntilItsFirstActivityStarts()
    {
        var beforeStart = new DateTimeOffset(2030, 5, 20, 9, 59, 0, TimeSpan.Zero);

        Assert.True(await PathBookingAsync(beforeStart));
        Assert.True(await PathBookingAsync(beforeStart, free: 1));
        Assert.False(await PathBookingAsync(beforeStart.AddMinutes(1)));
        Assert.False(await PathBookingAsync(beforeStart, TimeWindowState.Closed));
        Assert.False(await PathBookingAsync(beforeStart, kinds: ReservationKinds.None));
        Assert.False(await PathBookingAsync(beforeStart, free: 0));
        Assert.False(await PathBookingAsync(beforeStart, withTerms: false));
        queries.PathPage = null;
        Assert.Null(await new GetProgramPath(queries, time).ExecuteAsync(1));
    }

    [Fact]
    public async Task HiddenEditionGivesNothing()
    {
        queries.Source = null;

        Assert.Null(await new GetProgram(queries, time).ExecuteAsync(1, new ProgramFilter()));
    }

    [Fact]
    public async Task StatsDoNotDependOnFilters()
    {
        var page = await PageAsync(
            new ProgramFilter(Day: Second),
            Term(1, offerId: 1, capacity: 20, reserved: 5),
            Term(2, offerId: 2, day: Second, capacity: 10, reserved: 10),
            Term(3, offerId: 2, day: Second, capacity: null));

        Assert.Equal(new ProgramStats(2, 15), page.Stats);
        Assert.Equal([First, Second], page.Days);
        Assert.Equal([2, 3], page.Terms.Select(t => t.SlotId));
    }

    [Fact]
    public async Task RegistrationBadgeDoesNotDependOnFilters()
    {
        var page = await PageAsync(new ProgramFilter(Day: Second), Term(1, capacity: 10), Term(2, day: Second, capacity: null));

        Assert.True(page.TakesReservations);
    }

    [Fact]
    public async Task OpenAccessProgramTakesNoReservations()
    {
        var page = await PageAsync(new ProgramFilter(), Term(1, capacity: null));

        Assert.False(page.TakesReservations);
    }

    [Fact]
    public async Task CancelledTermAddsNoFreePlaces()
    {
        var page = await PageAsync(new ProgramFilter(), Term(1, capacity: 20, cancelled: true));

        Assert.Equal(0, page.Stats.FreePlaces);
    }

    [Fact]
    public async Task SelectedEventNarrowsTermsDaysStatsAndImage()
    {
        var page = await PageAsync(
            new ProgramFilter(MainEventId: 5),
            Term(1, offerId: 1, mainEventId: 5),
            Term(2, offerId: 2, mainEventId: 6, day: Second));

        Assert.Equal(5, page.MainEventId);
        Assert.Equal([1], page.Terms.Select(t => t.SlotId));
        Assert.Equal([First], page.Days);
        Assert.Equal(1, page.Stats.Activities);
        Assert.Equal(page.MainEvents[0].ImageId, page.ImageId);
    }

    [Fact]
    public async Task UnknownEventIsIgnored()
    {
        var page = await PageAsync(new ProgramFilter(MainEventId: 99), Term(1));

        Assert.Null(page.MainEventId);
        Assert.Single(page.Terms);
    }

    [Fact]
    public async Task OptionsShowOnlyWhatIsInTheProgram()
    {
        var page = await PageAsync(new ProgramFilter(), Term(1));

        Assert.Equal([7], page.Units.Select(o => o.Id));
        Assert.Equal([3], page.ActivityTypes.Select(o => o.Id));
    }

    [Theory]
    [InlineData("druk", 1)]
    [InlineData("L-202", 2)]
    [InlineData("budynek m", 2)]
    public void SearchLooksAtTitleRoomAndBuilding(string search, int expected)
    {
        ProgramTerm[] terms = [Term(1), Term(2, title: "Robot", room: "L-202", building: "Budynek M")];

        Assert.Equal([expected], ProgramNarrowing.Terms(terms, new ProgramFilter(Search: search)).Select(t => t.SlotId));
    }

    [Fact]
    public void DictionaryFiltersNarrowTerms()
    {
        ProgramTerm[] terms = [Term(1), Term(2, unit: 70), Term(3, field: 80), Term(4, type: 30), Term(5, group: 90)];

        Assert.Equal([2], ProgramNarrowing.Terms(terms, new ProgramFilter(UnitId: 70)).Select(t => t.SlotId));
        Assert.Equal([3], ProgramNarrowing.Terms(terms, new ProgramFilter(ScienceFieldId: 80)).Select(t => t.SlotId));
        Assert.Equal([4], ProgramNarrowing.Terms(terms, new ProgramFilter(ActivityTypeId: 30)).Select(t => t.SlotId));
        Assert.Equal([5], ProgramNarrowing.Terms(terms, new ProgramFilter(TargetGroupId: 90)).Select(t => t.SlotId));
    }

    [Fact]
    public void ScopesSeparateFreePlacesFromOpenAccess()
    {
        ProgramTerm[] terms =
        [
            Term(1, capacity: 10),
            Term(2, capacity: 10, reserved: 10),
            Term(3, capacity: null),
            Term(4, capacity: 10, kinds: ReservationKinds.None, inPath: true),
            Term(5, capacity: 10, cancelled: true),
        ];

        Assert.Equal([1], ProgramNarrowing.Terms(terms, new ProgramFilter(Scope: ProgramScope.FreePlaces)).Select(t => t.SlotId));
        Assert.Equal([3], ProgramNarrowing.Terms(terms, new ProgramFilter(Scope: ProgramScope.OpenAccess)).Select(t => t.SlotId));
    }

    private sealed class FakeProgramQueries : IProgramQueries
    {
        public ProgramSource? Source { get; set; }

        public ProgramActivity? Activity { get; set; }

        public ProgramPathPage? PathPage { get; set; }

        public Task<ProgramSource?> GetAsync(int editionId, DateOnly today, CancellationToken ct = default) => Task.FromResult(Source);

        public Task<ProgramActivity?> ActivityAsync(int offerId, DateOnly today, CancellationToken ct = default) =>
            Task.FromResult(Activity);

        public Task<ProgramPathPage?> PathAsync(int pathId, DateOnly today, CancellationToken ct = default) =>
            Task.FromResult(PathPage);

        public Task<IReadOnlyList<PublicEdition>> CurrentEditionsAsync(DateOnly today, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PublicEdition>>([]);
    }
}