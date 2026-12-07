using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Accounts;

[Collection(DatabaseCollection.Name)]
public sealed class CoordinatorScopeTests(DatabaseFixture fixture)
{
    private async Task<T> RunAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        return await action(scope.ServiceProvider);
    }

    private Task<AppDbContext> DbAsync() => fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    private Task<Result<int>> AddAsync(CoordinatorScopeInput input) =>
        RunAsync(s => s.GetRequiredService<AddCoordinatorScope>().ExecuteAsync(input));

    [LocalDbFact]
    public async Task ScopesAreAddedListedAndRemoved()
    {
        string userId;
        int editionId, mainEventId, unitId;
        await using (var db = await DbAsync())
        {
            userId = await TestData.AdminIdAsync(db);
            var (edition, mainEvent) = await TestData.EditionAsync(db);
            var unit = DictionaryEntry.Create(DictionaryKind.Unit, $"Wydział {Guid.NewGuid().ToString("N")[..6]}", null, 10);
            db.Add(unit);
            await db.SaveChangesAsync();
            (editionId, mainEventId, unitId) = (edition.Id, mainEvent.Id, unit.Id);
        }

        var eventScope = await AddAsync(new CoordinatorScopeInput(userId, editionId, mainEventId, null));
        var unitScope = await AddAsync(new CoordinatorScopeInput(userId, editionId, null, unitId));
        var again = await AddAsync(new CoordinatorScopeInput(userId, editionId, null, unitId));

        Assert.True(eventScope.Succeeded && unitScope.Succeeded);
        Assert.Equal(AppErrors.ScopeExists, again.Error);
        var listed = (await RunAsync(s => s.GetRequiredService<ListCoordinatorScopes>().ExecuteAsync(userId)))
            .Where(s => s.EditionId == editionId).ToList();
        Assert.Equal([false, true], listed.Select(s => s.IsUnit));
        Assert.Equal("Piknik", listed[0].TargetPl);
        Assert.StartsWith("Wydział", listed[1].TargetPl, StringComparison.Ordinal);

        Assert.True((await RunAsync(s => s.GetRequiredService<RemoveCoordinatorScope>().ExecuteAsync(userId, eventScope.Value))).Succeeded);
        await using var check = await DbAsync();
        Assert.False(await check.CoordinatorScopes.AnyAsync(s => s.Id == eventScope.Value));
        Assert.True(await check.CoordinatorScopes.AnyAsync(s => s.Id == unitScope.Value));
    }
}