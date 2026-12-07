using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Common;
using UbbEvents.Application.Dictionaries;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Dictionaries;

[Collection(DatabaseCollection.Name)]
public sealed class DictionaryRemovalTests(DatabaseFixture fixture)
{
    private async Task<int> AddAsync(DictionaryKind kind, string name)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        var unique = $"{name} {Guid.NewGuid().ToString("N")[..6]}";
        return (await scope.ServiceProvider.GetRequiredService<SaveDictionaryEntry>()
            .ExecuteAsync(new DictionaryEntryInput(kind, null, unique, null, 10))).Value;
    }

    private async Task<Result> SetActiveAsync(DictionaryKind kind, int id, bool active)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        return await scope.ServiceProvider.GetRequiredService<SetDictionaryEntryActive>().ExecuteAsync(kind, id, active);
    }

    private async Task<Result> DeleteAsync(DictionaryKind kind, int id)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        return await scope.ServiceProvider.GetRequiredService<DeleteDictionaryEntry>().ExecuteAsync(kind, id);
    }

    private async Task<DictionaryItem?> FindAsync(DictionaryKind kind, int id)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        return (await scope.ServiceProvider.GetRequiredService<ListDictionaryEntries>().ExecuteAsync(kind))
            .FirstOrDefault(i => i.Id == id);
    }

    [LocalDbFact]
    public async Task HiddenEntryStaysOnListAndCanBeRestored()
    {
        var id = await AddAsync(DictionaryKind.TargetGroup, "Seniorzy");

        Assert.True((await SetActiveAsync(DictionaryKind.TargetGroup, id, active: false)).Succeeded);
        Assert.False((await FindAsync(DictionaryKind.TargetGroup, id))!.IsActive);

        Assert.True((await SetActiveAsync(DictionaryKind.TargetGroup, id, active: true)).Succeeded);
        Assert.True((await FindAsync(DictionaryKind.TargetGroup, id))!.IsActive);
    }

    [LocalDbFact]
    public async Task UnusedEntryIsDeleted()
    {
        var id = await AddAsync(DictionaryKind.EquipmentType, "Rzutnik");

        Assert.True((await DeleteAsync(DictionaryKind.EquipmentType, id)).Succeeded);
        Assert.Null(await FindAsync(DictionaryKind.EquipmentType, id));
    }

    [LocalDbFact]
    public async Task EntryUsedByOfferIsNotDeleted()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var offer = await TestData.AcceptedOfferAsync(db, mainEvent);
        var fieldId = await db.Offers.Where(o => o.Id == offer.Id).Select(o => o.ScienceFieldId!.Value).SingleAsync();

        var result = await DeleteAsync(DictionaryKind.ScienceField, fieldId);

        Assert.Equal(AppErrors.InUse, result.Error);
        Assert.NotNull(await FindAsync(DictionaryKind.ScienceField, fieldId));
        Assert.True((await SetActiveAsync(DictionaryKind.ScienceField, fieldId, active: false)).Succeeded);
        await SetActiveAsync(DictionaryKind.ScienceField, fieldId, active: true);
    }

    [LocalDbFact]
    public async Task MissingEntryIsReportedAsNotFound()
    {
        Assert.Equal(AppErrors.NotFound, (await SetActiveAsync(DictionaryKind.Unit, 999_999, active: false)).Error);
        Assert.Equal(AppErrors.NotFound, (await DeleteAsync(DictionaryKind.Unit, 999_999)).Error);
    }
}
