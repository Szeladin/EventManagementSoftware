using UbbEvents.Application.Schedule;

namespace UbbEvents.Web.Formatting;

public static class EventChoice
{
    public static IEnumerable<IGrouping<string, ScheduleEventOption>> ByEdition(this IEnumerable<ScheduleEventOption> events) =>
        events.GroupBy(e => UiLanguage.Pick(e.EditionNamePl, e.EditionNameEn));

    public static string? EditionOf(this IEnumerable<ScheduleEventOption> events, int? mainEventId) =>
        events.FirstOrDefault(e => e.Id == mainEventId) is { } chosen ? UiLanguage.Pick(chosen.EditionNamePl, chosen.EditionNameEn) : null;
}
