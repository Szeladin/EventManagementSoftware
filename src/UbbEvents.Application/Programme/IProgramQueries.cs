namespace UbbEvents.Application.Programme;

public interface IProgramQueries
{
    Task<ProgramSource?> GetAsync(int editionId, DateOnly today, CancellationToken ct = default);

    Task<ProgramActivity?> ActivityAsync(int offerId, DateOnly today, CancellationToken ct = default);

    Task<ProgramPathPage?> PathAsync(int pathId, DateOnly today, CancellationToken ct = default);

    Task<IReadOnlyList<PublicEdition>> CurrentEditionsAsync(DateOnly today, CancellationToken ct = default);
}