using UbbEvents.Domain.Editions;

namespace UbbEvents.Application.Editions;

public static class ScheduleDates
{
    public static IReadOnlyDictionary<int, (DateOnly Start, DateOnly End)> Snapshot(Edition edition) =>
        edition.MainEvents.Where(m => m.Id != 0).ToDictionary(m => m.Id, m => (m.StartDate, m.EndDate));

    public static async Task<bool> MovedOutsideAsync(
        IEditionRepository editions, Edition edition, IReadOnlyDictionary<int, (DateOnly Start, DateOnly End)> before,
        CancellationToken ct = default)
    {
        foreach (var mainEvent in edition.MainEvents)
        {
            if (before.TryGetValue(mainEvent.Id, out var old)
                && old != (mainEvent.StartDate, mainEvent.EndDate)
                && await editions.HasScheduleOutsideAsync(mainEvent.Id, mainEvent.StartDate, mainEvent.EndDate, ct))
            {
                return true;
            }
        }

        return false;
    }
}