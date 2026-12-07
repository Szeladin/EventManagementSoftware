using Microsoft.EntityFrameworkCore;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Seeding;

internal static class DictionarySeeder
{
    private static readonly (DictionaryKind Kind, string Pl, string En)[] Defaults =
    [
        (DictionaryKind.ActivityType, "Warsztat", "Workshop"),
        (DictionaryKind.ActivityType, "Laboratorium", "Laboratory"),
        (DictionaryKind.ActivityType, "Wykład", "Lecture"),
        (DictionaryKind.ActivityType, "Pokaz", "Demonstration"),
        (DictionaryKind.ActivityType, "Stoisko", "Stand"),
        (DictionaryKind.TargetGroup, "Przedszkole", "Preschool"),
        (DictionaryKind.TargetGroup, "Szkoła podstawowa", "Primary school"),
        (DictionaryKind.TargetGroup, "Szkoła średnia", "Secondary school"),
        (DictionaryKind.TargetGroup, "Studenci", "Students"),
        (DictionaryKind.TargetGroup, "Dorośli", "Adults"),
        (DictionaryKind.TargetGroup, "Wszyscy", "Everyone"),
        (DictionaryKind.ScienceField, "Nauki inżynieryjno-techniczne", "Engineering and technology"),
        (DictionaryKind.ScienceField, "Nauki ścisłe i przyrodnicze", "Natural sciences"),
        (DictionaryKind.ScienceField, "Nauki medyczne i nauki o zdrowiu", "Medical and health sciences"),
        (DictionaryKind.ScienceField, "Nauki społeczne", "Social sciences"),
        (DictionaryKind.ScienceField, "Nauki humanistyczne", "Humanities"),
        (DictionaryKind.ScienceField, "Sztuka", "Arts"),
        (DictionaryKind.EquipmentType, "Rzutnik", "Projector"),
        (DictionaryKind.EquipmentType, "Stół", "Table"),
        (DictionaryKind.EquipmentType, "Dostęp do prądu", "Power supply"),
        (DictionaryKind.EquipmentType, "Namiot", "Tent"),
        (DictionaryKind.EquipmentType, "Nagłośnienie", "Sound system"),
    ];

    private static readonly string[] TypesWithoutScheduleAndLimit = ["Stoisko"];

    public static async Task SeedAsync(AppDbContext db, CancellationToken ct)
    {
        foreach (var group in Defaults.GroupBy(d => d.Kind))
        {
            if (await HasEntriesAsync(db, group.Key, ct))
            {
                continue;
            }

            var sortOrder = 0;
            foreach (var (kind, pl, en) in group)
            {
                sortOrder += 10;
                var entry = DictionaryEntry.Create(kind, pl, en, sortOrder);
                if (entry is ActivityType type && TypesWithoutScheduleAndLimit.Contains(pl))
                {
                    type.SetFormSections(hasSchedule: false, hasParticipantLimit: false);
                }

                db.Add(entry);
            }
        }

        await db.SaveChangesAsync(ct);
    }

    private static Task<bool> HasEntriesAsync(AppDbContext db, DictionaryKind kind, CancellationToken ct) => kind switch
    {
        DictionaryKind.Unit => db.Units.AnyAsync(ct),
        DictionaryKind.ScienceField => db.ScienceFields.AnyAsync(ct),
        DictionaryKind.ActivityType => db.ActivityTypes.AnyAsync(ct),
        DictionaryKind.TargetGroup => db.TargetGroups.AnyAsync(ct),
        DictionaryKind.EquipmentType => db.EquipmentTypes.AnyAsync(ct),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}