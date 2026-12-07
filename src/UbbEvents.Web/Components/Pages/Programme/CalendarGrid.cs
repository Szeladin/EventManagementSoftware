using System.Globalization;
using UbbEvents.Application.Programme;

namespace UbbEvents.Web.Components.Pages.Programme;

public sealed record CalendarColumn(string Name, IReadOnlyList<ProgramTerm> Terms);

public static class CalendarGrid
{
    public static (int First, int Last) Hours(IReadOnlyCollection<ProgramTerm> terms) => (
        Math.Max(0, terms.Min(t => t.StartTime.Minute == 0 ? t.StartTime.Hour - 1 : t.StartTime.Hour)),
        Math.Min(24, terms.Max(t => t.EndTime.Hour + 1)));

    public static IReadOnlyList<IReadOnlyList<ProgramTerm>> Lanes(IEnumerable<ProgramTerm> terms)
    {
        var lanes = new List<List<ProgramTerm>>();
        foreach (var term in terms.OrderBy(t => t.StartTime).ThenBy(t => t.EndTime))
        {
            var lane = lanes.FirstOrDefault(l => l[^1].EndTime <= term.StartTime);
            if (lane is null)
            {
                lanes.Add([term]);
            }
            else
            {
                lane.Add(term);
            }
        }

        return lanes;
    }

    public static IReadOnlyList<CalendarColumn> ByRoom(IEnumerable<ProgramTerm> terms, Func<ProgramTerm, string> room) =>
        [.. terms
            .GroupBy(room)
            .OrderBy(g => g.Key, StringComparer.CurrentCulture)
            .SelectMany(g => Lanes(g).Select(lane => new CalendarColumn(g.Key, lane)))];

    public static IReadOnlyList<CalendarColumn> Together(IEnumerable<ProgramTerm> terms, string firstName) =>
        [.. Lanes(terms).Select((lane, index) => new CalendarColumn(index == 0 ? firstName : "", lane))];

    public static int Minutes(TimeOnly time) => time.Hour * 60 + time.Minute;

    public static string InHours(int minutes) => (minutes / 60m).ToString("0.####", CultureInfo.InvariantCulture);
}