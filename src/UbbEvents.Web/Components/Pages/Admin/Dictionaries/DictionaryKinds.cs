using UbbEvents.Domain.Dictionaries;

namespace UbbEvents.Web.Components.Pages.Admin.Dictionaries;

public static class DictionaryKinds
{
    private static readonly (DictionaryKind Kind, string Slug)[] Slugs =
    [
        (DictionaryKind.Unit, "units"),
        (DictionaryKind.ScienceField, "science-fields"),
        (DictionaryKind.ActivityType, "activity-types"),
        (DictionaryKind.TargetGroup, "target-groups"),
        (DictionaryKind.EquipmentType, "equipment-types"),
    ];

    public static IEnumerable<DictionaryKind> All => Slugs.Select(s => s.Kind);

    public static string Href(DictionaryKind kind) => "admin/dictionaries/" + Slugs.First(s => s.Kind == kind).Slug;

    public static DictionaryKind? FromSlug(string? slug)
    {
        if (string.IsNullOrEmpty(slug))
        {
            return DictionaryKind.Unit;
        }

        foreach (var (kind, value) in Slugs)
        {
            if (value.Equals(slug, StringComparison.OrdinalIgnoreCase))
            {
                return kind;
            }
        }

        return null;
    }
}