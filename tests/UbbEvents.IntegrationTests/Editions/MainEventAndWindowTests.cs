using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Common;
using UbbEvents.Application.Editions;
using UbbEvents.Domain.Editions;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Editions;

[Collection(DatabaseCollection.Name)]
public sealed class MainEventAndWindowTests(DatabaseFixture fixture)
{
    private async Task<T> RunAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        return await action(scope.ServiceProvider);
    }

    private Task<AppDbContext> DbAsync() => fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    private static MainEventInput Event(Edition edition, MainEvent mainEvent, DateOnly start, DateOnly end) =>
        new(edition.Id, mainEvent.Id, mainEvent.NamePl, null, null, null, start, end);

    private Task<Result<int>> SaveEventAsync(MainEventInput input) =>
        RunAsync(s => s.GetRequiredService<SaveMainEvent>().ExecuteAsync(input));

    [LocalDbFact]
    public async Task EventCannotBeShortenedPastItsSlot()
    {
        await using var db = await DbAsync();
        var (edition, mainEvent) = await TestData.EditionAsync(db);
        var offer = await TestData.AcceptedOfferAsync(db, mainEvent);
        await TestData.SlotAsync(db, offer, mainEvent, capacity: 20);

        var rejected = await SaveEventAsync(Event(edition, mainEvent, TestData.LastDay, TestData.LastDay));
        var kept = await SaveEventAsync(Event(edition, mainEvent, TestData.FirstDay, TestData.FirstDay));

        Assert.Equal(AppErrors.ScheduleOutsideDates, rejected.Error);
        Assert.True(kept.Succeeded);
        await using var check = await DbAsync();
        var saved = await check.Set<MainEvent>().SingleAsync(m => m.Id == mainEvent.Id);
        Assert.Equal((TestData.FirstDay, TestData.FirstDay), (saved.StartDate, saved.EndDate));
    }

    [LocalDbFact]
    public async Task EventWithOffersIsKept()
    {
        int editionId, mainEventId;
        await using (var db = await DbAsync())
        {
            var (edition, mainEvent) = await TestData.EditionAsync(db);
            edition.AddMainEvent("Wykłady", null, null, null, TestData.FirstDay, TestData.FirstDay);
            await db.SaveChangesAsync();
            await TestData.AcceptedOfferAsync(db, mainEvent);
            (editionId, mainEventId) = (edition.Id, mainEvent.Id);
        }

        var result = await RunAsync(s => s.GetRequiredService<DeleteMainEvent>().ExecuteAsync(editionId, mainEventId));

        Assert.Equal(AppErrors.InUse, result.Error);
    }

    [LocalDbFact]
    public async Task WindowsAreSavedAndReadBack()
    {
        await using var db = await DbAsync();
        var (edition, _) = await TestData.EditionAsync(db);
        var registration = new WindowDates(TestData.FirstDay.AddDays(-14), TestData.LastDay);

        var saved = await RunAsync(s => s.GetRequiredService<SetTimeWindows>().ExecuteAsync(
            new TimeWindowsInput(edition.Id, null, null, registration)));

        Assert.Empty(saved.Value!);
        var details = (await RunAsync(s => s.GetRequiredService<GetEdition>().ExecuteAsync(edition.Id)))!;
        var window = Assert.Single(details.Windows);
        Assert.Equal((TimeWindowKind.Registration, registration.OpensOn, registration.ClosesOn), (window.Kind, window.OpensOn, window.ClosesOn));
    }
}