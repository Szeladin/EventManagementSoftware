using UbbEvents.Domain.Editions;

namespace UbbEvents.Web.Components.Pages.Admin.Editions;

public enum EditionTab
{
    Details,
    Events,
    Images,
    Windows,
    Places,
    Reservations,
}

public static class EditionTabs
{
    private static readonly (EditionTab Tab, string Slug)[] All =
    [
        (EditionTab.Details, "details"),
        (EditionTab.Events, "events"),
        (EditionTab.Images, "images"),
        (EditionTab.Windows, "windows"),
        (EditionTab.Places, "places"),
        (EditionTab.Reservations, "reservations"),
    ];

    public static IEnumerable<EditionTab> Tabs => All.Select(t => t.Tab);

    public static string Href(int editionId, EditionTab tab) => $"admin/editions/{editionId}/{All.Single(t => t.Tab == tab).Slug}";

    public static EditionTab Find(string? slug) => All.FirstOrDefault(t => t.Slug == slug, All[0]).Tab;

    public static string StatusBadge(EditionStatus status) => status switch
    {
        EditionStatus.Published => "badge-ok",
        EditionStatus.Finished => "badge-info",
        _ => "badge-mute",
    };

    public static string WindowBadge(TimeWindowState state) => state switch
    {
        TimeWindowState.Open => "badge-ok",
        TimeWindowState.Scheduled => "badge-info",
        _ => "badge-mute",
    };
}