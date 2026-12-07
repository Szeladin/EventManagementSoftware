using System.Globalization;
using UbbEvents.Application.Programme;

namespace UbbEvents.Web.Components.Pages.Programme;

public static class ProgramView
{
    public const string ScopeOpen = "bez-zapisow";
    public const string ScopeFree = "wolne";
    public const string ScopePaths = "sciezki";
    public const string ViewCalendar = "kalendarz";
    public const string LayoutAll = "razem";
    public const int SearchMaxLength = 100;

    public static ProgramFilter Filter(
        DateOnly? day, int? unit, int? field, int? type, int? group, string? search, string? scope, int? mainEvent) =>
        new(day, unit, field, type, group, Search(search), scope switch
        {
            ScopeOpen => ProgramScope.OpenAccess,
            ScopeFree => ProgramScope.FreePlaces,
            _ => ProgramScope.All,
        }, mainEvent);

    public static int? Number(string? value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0 ? number : null;

    public static DateOnly? ParseDay(string? value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? parsed : null;

    public static string? KnownScope(string? value) => value is ScopeOpen or ScopeFree or ScopePaths ? value : null;

    public static bool ByType(string? type, string? scope) => Number(type) is null && KnownScope(scope) is null;

    public static string? KnownView(string? value) => value == ViewCalendar ? value : null;

    public static string? KnownLayout(string? value) => value == LayoutAll ? value : null;

    public static DateOnly ShownDay(IReadOnlyList<DateOnly> days, DateOnly? chosen, DateOnly today) =>
        chosen is DateOnly day && days.Contains(day) ? day
        : days.Contains(today) ? today
        : days[0];

    public static string? Search(string? value)
    {
        var text = value?.Trim();
        return string.IsNullOrEmpty(text) ? null : text[..Math.Min(text.Length, SearchMaxLength)];
    }
}