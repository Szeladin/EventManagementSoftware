using UbbEvents.Domain.Dictionaries;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Dictionaries;

internal static class DictionaryTables
{
    public static IQueryable<DictionaryEntry> Of(AppDbContext db, DictionaryKind kind) => kind switch
    {
        DictionaryKind.Unit => db.Units,
        DictionaryKind.ScienceField => db.ScienceFields,
        DictionaryKind.ActivityType => db.ActivityTypes,
        DictionaryKind.TargetGroup => db.TargetGroups,
        DictionaryKind.EquipmentType => db.EquipmentTypes,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}