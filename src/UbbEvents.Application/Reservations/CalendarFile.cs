using System.Globalization;
using System.Text;

namespace UbbEvents.Application.Reservations;

public sealed record CalendarEvent(string Uid, string Summary, DateTime LocalStart, DateTime LocalEnd, string? Location, string? Description);

public static class CalendarFile
{
    public const string ContentType = "text/calendar; charset=utf-8";

    private const int MaxLineBytes = 75;

    public static string Uid(int reservationId) => $"rezerwacja-{reservationId}@wydarzenia.ubb.edu.pl";

    public static string Build(IReadOnlyList<CalendarEvent> events, TimeZoneInfo zone, DateTimeOffset now)
    {
        var text = new StringBuilder();
        Line(text, "BEGIN:VCALENDAR");
        Line(text, "VERSION:2.0");
        Line(text, "PRODID:-//UBB//Wydarzenia UBB//PL");
        Line(text, "CALSCALE:GREGORIAN");
        Line(text, "METHOD:PUBLISH");
        foreach (var item in events)
        {
            Line(text, "BEGIN:VEVENT");
            Line(text, "UID:" + Escape(item.Uid));
            Line(text, "DTSTAMP:" + Utc(now.UtcDateTime));
            Line(text, "DTSTART:" + Utc(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(item.LocalStart, DateTimeKind.Unspecified), zone)));
            Line(text, "DTEND:" + Utc(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(item.LocalEnd, DateTimeKind.Unspecified), zone)));
            Line(text, "SUMMARY:" + Escape(item.Summary));
            if (!string.IsNullOrWhiteSpace(item.Location))
            {
                Line(text, "LOCATION:" + Escape(item.Location));
            }

            if (!string.IsNullOrWhiteSpace(item.Description))
            {
                Line(text, "DESCRIPTION:" + Escape(item.Description));
            }

            Line(text, "END:VEVENT");
        }

        Line(text, "END:VCALENDAR");
        return text.ToString();
    }

    private static string Utc(DateTime value) => value.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    private static string Escape(string value) => value
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace(";", "\\;", StringComparison.Ordinal)
        .Replace(",", "\\,", StringComparison.Ordinal)
        .Replace("\r\n", "\\n", StringComparison.Ordinal)
        .Replace("\n", "\\n", StringComparison.Ordinal);

    private static void Line(StringBuilder text, string line)
    {
        var bytes = 0;
        var limit = MaxLineBytes;
        foreach (var rune in line.EnumerateRunes())
        {
            var size = rune.Utf8SequenceLength;
            if (bytes + size > limit)
            {
                text.Append("\r\n ");
                bytes = 0;
                limit = MaxLineBytes - 1;
            }

            text.Append(rune.ToString());
            bytes += size;
        }

        text.Append("\r\n");
    }
}