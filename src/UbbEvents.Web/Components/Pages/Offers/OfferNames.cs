using UbbEvents.Application.Offers;
using UbbEvents.Web.Formatting;

namespace UbbEvents.Web.Components.Pages.Offers;

public static class OfferNames
{
    public static string Of(IReadOnlyList<NamedOption> options, int? id, string none) =>
        options.FirstOrDefault(o => o.Id == id) is { } option ? UiLanguage.Pick(option.NamePl, option.NameEn) : none;

    public static string? Location(OfferFormOptions options, int? id) =>
        options.Locations.FirstOrDefault(l => l.Id == id) is { } location ? PlaceText.Of(location.Name, location.BuildingName) : null;
}