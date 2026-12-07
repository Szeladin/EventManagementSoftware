namespace UbbEvents.Application.Schedule;

public static class CurrentEvent
{
    public static ScheduleEventOption? Pick(IReadOnlyList<ScheduleEventOption> events, int? asked, DateOnly today) =>
        events.FirstOrDefault(e => e.Id == asked)
        ?? events.Where(e => e.EndDate >= today).MinBy(e => e.StartDate)
        ?? (events.Count > 0 ? events[0] : null);

    public static DateOnly Day(ScheduleEventOption mainEvent, DateOnly today) =>
        today >= mainEvent.StartDate && today <= mainEvent.EndDate ? today : mainEvent.StartDate;
}
