using System.Globalization;

namespace UbbEvents.Web.Formatting;

public static class DateText
{
    public static string Day(DateOnly date) => date.ToString("d MMMM yyyy", CultureInfo.CurrentCulture);

    public static string WeekDay(DateOnly date) => date.ToString("dddd, d MMMM yyyy", CultureInfo.CurrentCulture);

    public static string TimeRange(TimeOnly start, TimeOnly end) =>
        $"{start.ToString("HH:mm", CultureInfo.InvariantCulture)}–{end.ToString("HH:mm", CultureInfo.InvariantCulture)}";

    public static string ShortDay(DateOnly date) => date.ToString("ddd d.MM", CultureInfo.CurrentCulture);

    public static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string Range(DateOnly start, DateOnly end)
    {
        var culture = CultureInfo.CurrentCulture;
        if (start == end)
        {
            return Day(start);
        }

        if (start.Year == end.Year && start.Month == end.Month)
        {
            return $"{start.Day}–{Day(end)}";
        }

        var first = start.Year == end.Year ? start.ToString("d MMMM", culture) : Day(start);
        return $"{first} – {Day(end)}";
    }

    public static string Moment(DateTimeOffset moment, TimeProvider time) =>
        TimeZoneInfo.ConvertTime(moment, time.LocalTimeZone).ToString("d MMMM yyyy, HH:mm", CultureInfo.CurrentCulture);
}