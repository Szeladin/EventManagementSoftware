using UbbEvents.Domain.Editions;

namespace UbbEvents.Application.Editions;

public interface IEditionRepository
{
    Task<Edition?> FindAsync(int id, CancellationToken ct = default);

    Task<Edition?> FindByMainEventAsync(int mainEventId, CancellationToken ct = default);

    Task<bool> ExistsAsync(int id, CancellationToken ct = default);

    bool TrySetVersion(Edition edition, string? rowVersion);

    void Add(Edition edition);

    Task<EditionContents> ContentsAsync(int editionId, CancellationToken ct = default);

    Task RemoveAsync(Edition edition, CancellationToken ct = default);

    Task<bool> HasScheduleOutsideAsync(int mainEventId, DateOnly startDate, DateOnly endDate, CancellationToken ct = default);

    Task<int> UpcomingReservationsAsync(int editionId, DateOnly today, CancellationToken ct = default);
}