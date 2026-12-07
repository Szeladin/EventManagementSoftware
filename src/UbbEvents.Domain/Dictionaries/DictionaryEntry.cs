using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Dictionaries;

public abstract class DictionaryEntry
{
    public const int NameMaxLength = 150;
    public const int MaxSortOrder = 9999;

    public int Id { get; private set; }
    public string NamePl { get; private set; } = string.Empty;
    public string? NameEn { get; private set; }
    public bool IsActive { get; private set; } = true;
    public int SortOrder { get; private set; }

    public static DictionaryEntry Create(DictionaryKind kind, string namePl, string? nameEn, int sortOrder)
    {
        DictionaryEntry entry = kind switch
        {
            DictionaryKind.Unit => new Unit(),
            DictionaryKind.ScienceField => new ScienceField(),
            DictionaryKind.ActivityType => new ActivityType(),
            DictionaryKind.TargetGroup => new TargetGroup(),
            DictionaryKind.EquipmentType => new EquipmentType(),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        entry.Update(namePl, nameEn, sortOrder);
        return entry;
    }

    public void Update(string namePl, string? nameEn, int sortOrder)
    {
        if (sortOrder is < 0 or > MaxSortOrder)
        {
            throw new DomainException(DomainErrors.ValueOutOfRange);
        }

        NamePl = Text.Required(namePl, NameMaxLength);
        NameEn = Text.Optional(nameEn, NameMaxLength);
        SortOrder = sortOrder;
    }

    public void SetActive(bool active) => IsActive = active;
}