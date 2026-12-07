using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Common;
using UbbEvents.Application.Dictionaries;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Dictionaries;

[Collection(DatabaseCollection.Name)]
public sealed class DictionaryUseCaseTests(DatabaseFixture fixture)
{
    private static string Unique(string name) => $"{name} {Guid.NewGuid().ToString("N")[..6]}";

    private async Task<Result<int>> SaveAsync(DictionaryEntryInput input)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        return await scope.ServiceProvider.GetRequiredService<SaveDictionaryEntry>().ExecuteAsync(input);
    }

    private async Task<IReadOnlyList<DictionaryItem>> ListAsync(DictionaryKind kind)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        return await scope.ServiceProvider.GetRequiredService<ListDictionaryEntries>().ExecuteAsync(kind);
    }

    [LocalDbFact]
    public async Task NewEntryIsSavedAndListed()
    {
        var name = Unique("Wydział Budowy Maszyn");

        var result = await SaveAsync(new DictionaryEntryInput(DictionaryKind.Unit, null, $"  {name}  ", "Faculty", 10));

        Assert.True(result.Succeeded);
        var item = Assert.Single(await ListAsync(DictionaryKind.Unit), i => i.Id == result.Value);
        Assert.Equal(name, item.NamePl);
        Assert.True(item.IsActive);
    }

    [LocalDbFact]
    public async Task ExistingEntryIsUpdatedUnderItsOwnName()
    {
        var name = Unique("Grupa");
        var id = (await SaveAsync(new DictionaryEntryInput(DictionaryKind.TargetGroup, null, name, null, 10))).Value;

        var result = await SaveAsync(new DictionaryEntryInput(DictionaryKind.TargetGroup, id, name, "Group", 20));

        Assert.True(result.Succeeded);
        var item = Assert.Single(await ListAsync(DictionaryKind.TargetGroup), i => i.Id == id);
        Assert.Equal(("Group", 20), (item.NameEn, item.SortOrder));
    }

    [LocalDbFact]
    public async Task NameTakenByAnotherEntryIsRejected()
    {
        var result = await SaveAsync(new DictionaryEntryInput(DictionaryKind.ActivityType, null, "  Warsztat ", null, 999));

        Assert.Equal(AppErrors.DuplicateName, result.Error);
        Assert.Single(await ListAsync(DictionaryKind.ActivityType), i => i.NamePl == "Warsztat");
    }

    [LocalDbFact]
    public async Task MissingEntryIsReportedAsNotFound()
    {
        var result = await SaveAsync(new DictionaryEntryInput(DictionaryKind.ScienceField, 999_999, Unique("Dziedzina"), null, 10));

        Assert.Equal(AppErrors.NotFound, result.Error);
    }

    [LocalDbFact]
    public async Task BrokenDomainRuleComesBackAsItsCode()
    {
        var result = await SaveAsync(new DictionaryEntryInput(DictionaryKind.EquipmentType, null, "   ", null, 10));

        Assert.Equal(DomainErrors.NameRequired, result.Error);
    }

    [LocalDbFact]
    public async Task ActivityTypeKeepsChosenFormSections()
    {
        var name = Unique("Pokaz plenerowy");

        var result = await SaveAsync(new DictionaryEntryInput(
            DictionaryKind.ActivityType, null, name, null, 60, new ActivityTypeSections(HasSchedule: true, HasParticipantLimit: false)));

        var item = Assert.Single(await ListAsync(DictionaryKind.ActivityType), i => i.Id == result.Value);
        Assert.Equal(new ActivityTypeSections(true, false), item.Sections);
    }

    [LocalDbFact]
    public async Task ListIsOrderedBySortOrderThenName()
    {
        var prefix = Unique("Sprzęt");
        await SaveAsync(new DictionaryEntryInput(DictionaryKind.EquipmentType, null, prefix + " B", null, 5));
        await SaveAsync(new DictionaryEntryInput(DictionaryKind.EquipmentType, null, prefix + " A", null, 5));
        await SaveAsync(new DictionaryEntryInput(DictionaryKind.EquipmentType, null, prefix + " C", null, 1));

        var names = (await ListAsync(DictionaryKind.EquipmentType))
            .Where(i => i.NamePl.StartsWith(prefix, StringComparison.Ordinal))
            .Select(i => i.NamePl[^1..]);

        Assert.Equal(["C", "A", "B"], names);
    }
}