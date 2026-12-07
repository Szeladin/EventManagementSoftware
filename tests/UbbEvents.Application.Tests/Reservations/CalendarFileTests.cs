using System.Text;
using UbbEvents.Application.Reservations;

namespace UbbEvents.Application.Tests.Reservations;

public sealed class CalendarFileTests
{
    private static readonly TimeZoneInfo Warsaw = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");
    private static readonly DateTimeOffset Now = new(2030, 5, 10, 8, 0, 0, TimeSpan.Zero);

    private static CalendarEvent Event(DateTime start, string summary = "Druk 3D", string? location = "A, sala 016", string? description = null) =>
        new(CalendarFile.Uid(7), summary, start, start.AddMinutes(90), location, description);

    private static string[] Lines(string file) => file.Split("\r\n");

    [Fact]
    public void LocalTimesBecomeUtcInSummerAndWinter()
    {
        var file = CalendarFile.Build([Event(new DateTime(2030, 5, 20, 10, 0, 0)), Event(new DateTime(2030, 1, 15, 10, 0, 0))], Warsaw, Now);

        Assert.Equal(
            ["DTSTART:20300520T080000Z", "DTEND:20300520T093000Z", "DTSTART:20300115T090000Z", "DTEND:20300115T103000Z"],
            Lines(file).Where(l => l.StartsWith("DTSTART:", StringComparison.Ordinal) || l.StartsWith("DTEND:", StringComparison.Ordinal)));
        Assert.Contains("DTSTAMP:20300510T080000Z", Lines(file));
        Assert.Contains("UID:rezerwacja-7@wydarzenia.ubb.edu.pl", Lines(file));
    }

    [Fact]
    public void FileIsOneCalendarWithCrLfLines()
    {
        var file = CalendarFile.Build([Event(new DateTime(2030, 5, 20, 10, 0, 0))], Warsaw, Now);

        Assert.StartsWith("BEGIN:VCALENDAR\r\nVERSION:2.0\r\n", file, StringComparison.Ordinal);
        Assert.EndsWith("END:VEVENT\r\nEND:VCALENDAR\r\n", file, StringComparison.Ordinal);
        Assert.DoesNotContain('\n', file.Replace("\r\n", "", StringComparison.Ordinal));
    }

    [Fact]
    public void TextIsEscapedAndEmptyLocationIsLeftOut()
    {
        var file = CalendarFile.Build(
            [Event(new DateTime(2030, 5, 20, 10, 0, 0), summary: "Chemia, fizyka; a\\b", location: null, description: "Grupa\nPlan")], Warsaw, Now);

        Assert.Contains("SUMMARY:Chemia\\, fizyka\\; a\\\\b", Lines(file));
        Assert.Contains("DESCRIPTION:Grupa\\nPlan", Lines(file));
        Assert.DoesNotContain(Lines(file), l => l.StartsWith("LOCATION:", StringComparison.Ordinal));
    }

    [Fact]
    public void LongLinesAreFoldedWithoutSplittingLetters()
    {
        var summary = string.Concat(Enumerable.Repeat("Ścieżka żółwia ", 12)).Trim();

        var file = CalendarFile.Build([Event(new DateTime(2030, 5, 20, 10, 0, 0), summary: summary)], Warsaw, Now);

        Assert.All(Lines(file), l => Assert.True(Encoding.UTF8.GetByteCount(l) <= 75, l));
        Assert.Contains("SUMMARY:" + summary, Lines(file.Replace("\r\n ", "", StringComparison.Ordinal)));
    }
}