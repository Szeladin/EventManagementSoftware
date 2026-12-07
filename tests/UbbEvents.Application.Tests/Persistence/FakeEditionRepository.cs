using UbbEvents.Application.Editions;
using UbbEvents.Domain.Editions;

namespace UbbEvents.Application.Tests.Persistence;

public sealed class FakeEditionRepository : IEditionRepository
{
    public const string CurrentVersion = "v1";

    private readonly Dictionary<int, Edition> stored = [];

    public List<Edition> Added { get; } = [];

    public List<Edition> Removed { get; } = [];

    public Edition Store(int id, Edition edition)
    {
        stored[id] = edition;
        return edition;
    }

    public Task<Edition?> FindAsync(int id, CancellationToken ct = default) => Task.FromResult(stored.GetValueOrDefault(id));

    public Task<Edition?> FindByMainEventAsync(int mainEventId, CancellationToken ct = default) =>
        Task.FromResult(stored.Values.FirstOrDefault(e => e.MainEvents.Any(m => m.Id == mainEventId)));

    public Task<bool> ExistsAsync(int id, CancellationToken ct = default) => Task.FromResult(stored.ContainsKey(id));

    public bool TrySetVersion(Edition edition, string? rowVersion) => rowVersion == CurrentVersion;

    public void Add(Edition edition) => Added.Add(edition);

    public Dictionary<int, EditionContents> Contents { get; } = [];

    public Task<EditionContents> ContentsAsync(int editionId, CancellationToken ct = default) =>
        Task.FromResult(Contents.GetValueOrDefault(editionId) ?? new EditionContents(0, 0, 0, 0));

    public Task RemoveAsync(Edition edition, CancellationToken ct = default)
    {
        Removed.Add(edition);
        return Task.CompletedTask;
    }

    public Dictionary<int, List<DateOnly>> ScheduledDays { get; } = [];

    public Dictionary<int, int> Upcoming { get; } = [];

    public DateOnly? AskedFor { get; private set; }

    public Task<int> UpcomingReservationsAsync(int editionId, DateOnly today, CancellationToken ct = default)
    {
        AskedFor = today;
        return Task.FromResult(Upcoming.GetValueOrDefault(editionId));
    }

    public Task<bool> HasScheduleOutsideAsync(int mainEventId, DateOnly startDate, DateOnly endDate, CancellationToken ct = default) =>
        Task.FromResult(ScheduledDays.GetValueOrDefault(mainEventId, []).Any(day => day < startDate || day > endDate));
}