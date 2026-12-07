using UbbEvents.Application.Common;
using UbbEvents.Application.Editions;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Editions;

namespace UbbEvents.Application.Tests.Editions;

public sealed class MainEventAndWindowTests
{
    private static readonly DateOnly Start = new(2030, 5, 20);
    private static readonly DateOnly End = new(2030, 5, 22);

    private readonly FakeDatabase database = new();

    private Edition StoreEdition()
    {
        var edition = Edition.Create("Festiwal Nauki", null, null, null, Start, End);
        edition.AddMainEvent("Piknik", null, null, null, Start, End).WithId(5);
        return database.Editions.Store(1, edition);
    }

    private static MainEventInput Event(int? id, DateOnly start, DateOnly end) => new(1, id, "Piknik", null, null, null, start, end);

    private Task<Result<int>> SaveEventAsync(MainEventInput input) =>
        new SaveMainEvent(database, Access.Guard(Access.Admin)).ExecuteAsync(input);

    private Task<Result<IReadOnlyList<TimeWindowWarning>>> SetWindowsAsync(TimeWindowsInput input) =>
        new SetTimeWindows(database, Access.Guard(Access.Admin)).ExecuteAsync(input);

    [Fact]
    public async Task MainEventIsAddedWithinEdition()
    {
        var edition = StoreEdition();

        var result = await SaveEventAsync(Event(null, End, End) with { NamePl = " Wykłady " });

        Assert.True(result.Succeeded);
        Assert.Contains(edition.MainEvents, m => m.NamePl == "Wykłady" && m.StartDate == End);
        Assert.Equal(1, database.Saves);
    }

    [Fact]
    public async Task MainEventOutsideEditionReturnsItsCode()
    {
        StoreEdition();

        var result = await SaveEventAsync(Event(null, Start, End.AddDays(1)));

        Assert.Equal(DomainErrors.MainEventOutsideEdition, result.Error);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task ShorterEventKeepingItsScheduleIsSaved()
    {
        var edition = StoreEdition();
        database.Editions.ScheduledDays[5] = [Start];

        var result = await SaveEventAsync(Event(5, Start, Start));

        Assert.Equal(5, result.Value);
        Assert.Equal(Start, edition.MainEvents.Single().EndDate);
        Assert.Equal(1, database.Saves);
    }

    [Fact]
    public async Task ScheduleOutsideNewDatesRejectsTheChange()
    {
        StoreEdition();
        database.Editions.ScheduledDays[5] = [End];

        var result = await SaveEventAsync(Event(5, Start, Start));

        Assert.Equal(AppErrors.ScheduleOutsideDates, result.Error);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task EditionDatesMovingItsOnlyEventAreCheckedToo()
    {
        var edition = Edition.Create("Festiwal Nauki", null, null, null, Start, End);
        edition.AddMainEvent("Festiwal Nauki", null, null, null, Start, End).WithId(5);
        database.Editions.Store(1, edition);
        database.Editions.ScheduledDays[5] = [End];

        var result = await new SaveEdition(database, Access.Guard(Access.Admin)).ExecuteAsync(
            new EditionInput(1, "Festiwal Nauki", null, null, null, Start, Start, FakeEditionRepository.CurrentVersion));

        Assert.Equal(AppErrors.ScheduleOutsideDates, result.Error);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task MainEventIsRemovedFromDraft()
    {
        var edition = StoreEdition();

        var result = await new DeleteMainEvent(database, Access.Guard(Access.Admin)).ExecuteAsync(1, 5);

        Assert.True(result.Succeeded);
        Assert.Empty(edition.MainEvents);
        Assert.Equal(1, database.Saves);
    }

    [Fact]
    public async Task LastEventOfPublishedEditionIsKept()
    {
        var edition = StoreEdition();
        edition.Publish();

        var result = await new DeleteMainEvent(database, Access.Guard(Access.Admin)).ExecuteAsync(1, 5);

        Assert.Equal(DomainErrors.PublishRequiresMainEvent, result.Error);
        Assert.Single(edition.MainEvents);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task UnknownMainEventIsNotFound()
    {
        StoreEdition();

        Assert.Equal(AppErrors.NotFound, (await SaveEventAsync(Event(9, Start, End))).Error);
        Assert.Equal(AppErrors.NotFound, (await new DeleteMainEvent(database, Access.Guard(Access.Admin)).ExecuteAsync(1, 9)).Error);
        Assert.Equal(AppErrors.NotFound, (await SaveEventAsync(Event(null, Start, End) with { EditionId = 2 })).Error);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task WindowsAreSavedWithWarningsAndCleared()
    {
        var edition = StoreEdition();
        var submission = new WindowDates(Start.AddDays(-60), Start.AddDays(-10));
        var approval = new WindowDates(Start.AddDays(-50), Start.AddDays(-20));

        var saved = await SetWindowsAsync(new TimeWindowsInput(1, submission, approval, null));

        Assert.Equal([TimeWindowWarning.ApprovalEndsBeforeSubmission], saved.Value);
        Assert.Equal(2, edition.TimeWindows.Count);

        var cleared = await SetWindowsAsync(new TimeWindowsInput(1, submission, null, null));

        Assert.Empty(cleared.Value!);
        Assert.Equal(TimeWindowKind.OfferSubmission, Assert.Single(edition.TimeWindows).Kind);
        Assert.Equal(2, database.Saves);
    }

    [Fact]
    public async Task WindowEndingBeforeItStartsSavesNothing()
    {
        StoreEdition();

        var result = await SetWindowsAsync(new TimeWindowsInput(1, new WindowDates(Start, Start.AddDays(-1)), null, null));

        Assert.Equal(DomainErrors.DateRange, result.Error);
        Assert.Equal(0, database.Saves);
    }
}