namespace UbbEvents.Application.Paths;

public interface IPathQueries
{
    Task<IReadOnlyList<PathRow>> ListAsync(int mainEventId, CancellationToken ct = default);

    Task<PathEditor?> EditorAsync(int pathId, CancellationToken ct = default);

    Task<IReadOnlyList<PathTermRow>> DayTermsAsync(int mainEventId, DateOnly day, CancellationToken ct = default);
}