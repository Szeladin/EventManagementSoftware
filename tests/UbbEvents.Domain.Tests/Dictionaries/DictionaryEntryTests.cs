using UbbEvents.Domain.Common;
using UbbEvents.Domain.Dictionaries;

namespace UbbEvents.Domain.Tests.Dictionaries;

public class DictionaryEntryTests
{
    [Theory]
    [InlineData(DictionaryKind.Unit, typeof(Unit))]
    [InlineData(DictionaryKind.ScienceField, typeof(ScienceField))]
    [InlineData(DictionaryKind.ActivityType, typeof(ActivityType))]
    [InlineData(DictionaryKind.TargetGroup, typeof(TargetGroup))]
    [InlineData(DictionaryKind.EquipmentType, typeof(EquipmentType))]
    public void CreateReturnsEntryOfMatchingType(DictionaryKind kind, Type expected)
    {
        var entry = DictionaryEntry.Create(kind, "Nazwa", null, 10);

        Assert.IsType(expected, entry);
        Assert.True(entry.IsActive);
        Assert.Equal(10, entry.SortOrder);
    }

    [Fact]
    public void UpdateRequiresPolishName()
    {
        var entry = DictionaryEntry.Create(DictionaryKind.ActivityType, "Warsztat", "Workshop", 0);

        var ex = Assert.Throws<DomainException>(() => entry.Update(" ", "Workshop", 0));

        Assert.Equal(DomainErrors.NameRequired, ex.Code);
        Assert.Equal("Warsztat", entry.NamePl);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(DictionaryEntry.MaxSortOrder + 1)]
    public void UpdateRejectsSortOrderOutOfRange(int sortOrder)
    {
        var entry = DictionaryEntry.Create(DictionaryKind.Unit, "Wydział", null, 0);

        var ex = Assert.Throws<DomainException>(() => entry.Update("Wydział", null, sortOrder));

        Assert.Equal(DomainErrors.ValueOutOfRange, ex.Code);
    }

    [Fact]
    public void ActivityTypeShowsAllFormSectionsByDefault()
    {
        var type = (ActivityType)DictionaryEntry.Create(DictionaryKind.ActivityType, "Stoisko", null, 0);

        Assert.True(type.HasSchedule);
        Assert.True(type.HasParticipantLimit);

        type.SetFormSections(hasSchedule: false, hasParticipantLimit: false);

        Assert.False(type.HasSchedule);
        Assert.False(type.HasParticipantLimit);
    }
}
