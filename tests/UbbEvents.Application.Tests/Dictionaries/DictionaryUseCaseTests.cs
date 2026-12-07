using UbbEvents.Application.Common;
using UbbEvents.Application.Dictionaries;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Dictionaries;

namespace UbbEvents.Application.Tests.Dictionaries;

public sealed class DictionaryUseCaseTests
{
    private readonly FakeDatabase database = new();

    private FakeDictionaryRepository Repository => database.Dictionaries;

    private Task<Result<int>> SaveAsync(DictionaryEntryInput input) => new SaveDictionaryEntry(database, Access.Guard(Access.Admin)).ExecuteAsync(input);

    [Fact]
    public async Task NewEntryIsAddedAndSaved()
    {
        var result = await SaveAsync(new DictionaryEntryInput(DictionaryKind.Unit, null, " Wydział ", "Faculty", 10));

        Assert.True(result.Succeeded);
        var entry = Assert.Single(Repository.Added);
        Assert.Equal(("Wydział", "Faculty"), (entry.NamePl, entry.NameEn));
        Assert.Equal(1, database.Saves);
    }

    [Fact]
    public async Task TakenNameIsRejectedWithoutSaving()
    {
        Repository.Store(DictionaryKind.TargetGroup, 1, "Seniorzy");

        var result = await SaveAsync(new DictionaryEntryInput(DictionaryKind.TargetGroup, null, "seniorzy", null, 10));

        Assert.Equal(AppErrors.DuplicateName, result.Error);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task EntryKeepsItsOwnName()
    {
        var entry = Repository.Store(DictionaryKind.TargetGroup, 1, "Seniorzy");

        var result = await SaveAsync(new DictionaryEntryInput(DictionaryKind.TargetGroup, 1, "Seniorzy", "Seniors", 20));

        Assert.True(result.Succeeded);
        Assert.Equal(("Seniors", 20), (entry.NameEn, entry.SortOrder));
    }

    [Fact]
    public async Task BrokenDomainRuleReturnsItsCodeAndSavesNothing()
    {
        var result = await SaveAsync(new DictionaryEntryInput(DictionaryKind.EquipmentType, null, "   ", null, 10));

        Assert.Equal(DomainErrors.NameRequired, result.Error);
        Assert.Empty(Repository.Added);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task ActivityTypeGetsChosenSections()
    {
        await SaveAsync(new DictionaryEntryInput(DictionaryKind.ActivityType, null, "Pokaz", null, 10, new ActivityTypeSections(true, false)));

        var type = Assert.IsType<ActivityType>(Assert.Single(Repository.Added));
        Assert.Equal((true, false), (type.HasSchedule, type.HasParticipantLimit));
    }

    [Fact]
    public async Task HiddenEntryIsSaved()
    {
        var entry = Repository.Store(DictionaryKind.Unit, 5, "Instytut");

        var result = await new SetDictionaryEntryActive(database, Access.Guard(Access.Admin)).ExecuteAsync(DictionaryKind.Unit, 5, active: false);

        Assert.True(result.Succeeded);
        Assert.False(entry.IsActive);
        Assert.Equal(1, database.Saves);
    }

    [Fact]
    public async Task EntryInUseComesBackFromSave()
    {
        Repository.Store(DictionaryKind.ScienceField, 3, "Fizyka");
        database.NextSave = Result.Fail(AppErrors.InUse);

        var result = await new DeleteDictionaryEntry(database, Access.Guard(Access.Admin)).ExecuteAsync(DictionaryKind.ScienceField, 3);

        Assert.Equal(AppErrors.InUse, result.Error);
        Assert.Empty(Repository.Removed);
    }

    [Fact]
    public async Task MissingEntryIsNotFound()
    {
        Assert.Equal(AppErrors.NotFound, (await SaveAsync(new DictionaryEntryInput(DictionaryKind.Unit, 9, "X", null, 10))).Error);
        Assert.Equal(AppErrors.NotFound, (await new SetDictionaryEntryActive(database, Access.Guard(Access.Admin)).ExecuteAsync(DictionaryKind.Unit, 9, false)).Error);
        Assert.Equal(AppErrors.NotFound, (await new DeleteDictionaryEntry(database, Access.Guard(Access.Admin)).ExecuteAsync(DictionaryKind.Unit, 9)).Error);
        Assert.Equal(0, database.Saves);
    }
}
