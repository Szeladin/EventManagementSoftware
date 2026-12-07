using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Audit;
using UbbEvents.Application.Common;
using UbbEvents.Application.Privacy;
using UbbEvents.Domain.Audit;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Privacy;

[Collection(DatabaseCollection.Name)]
public sealed class ClauseVersionTests(DatabaseFixture fixture)
{
    private async Task<T> AsAdminAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        return await action(scope.ServiceProvider);
    }

    private Task<Result> AddAsync(int last, string content) => AsAdminAsync(s => s.GetRequiredService<AddClauseVersion>().ExecuteAsync(
        new ClauseInput(content, null, TestClock.Today.AddYears(30), last)));

    [LocalDbFact]
    public async Task PlannedVersionIsAddedWithoutItsContentInTheJournal()
    {
        var before = await AsAdminAsync(s => s.GetRequiredService<ListClauseVersions>().ExecuteAsync());
        Assert.True(before.Single(v => v.State == ClauseState.Current).HasPlaceholders);

        Assert.True((await AddAsync(before[0].VersionNo, "Nowa treść klauzuli")).Succeeded);
        Assert.Equal(AppErrors.Concurrency, (await AddAsync(before[0].VersionNo, "Druga treść")).Error);
        Assert.True((await AddAsync(before[0].VersionNo + 1, "Trzecia treść")).Succeeded);

        var after = await AsAdminAsync(s => s.GetRequiredService<ListClauseVersions>().ExecuteAsync());
        Assert.Equal((before[0].VersionNo + 1, ClauseState.Planned, "Nowa treść klauzuli"), (after[1].VersionNo, after[1].State, after[1].ContentPl));
        Assert.Equal(before.Count + 2, after.Count);
        await using var db = await fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        var id = await db.PrivacyClauseVersions.Where(v => v.VersionNo == after[1].VersionNo).Select(v => v.Id).SingleAsync();
        var entries = await db.AuditEntries.Where(e => e.EntityType == AuditEntities.ClauseVersion && e.Action == AuditAction.Create).ToListAsync();
        var entry = Assert.Single(entries, e => e.EntityId == id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.DoesNotContain(entry.Changes!, c => c.After?.Contains("Nowa treść", StringComparison.Ordinal) == true);
    }
}
