namespace UbbEvents.Application.Editions;

public interface IEditionQueries
{
    Task<IReadOnlyList<EditionListItem>> ListAsync(DateOnly today, CancellationToken ct = default);

    Task<EditionDetails?> GetAsync(int id, DateOnly today, CancellationToken ct = default);
}