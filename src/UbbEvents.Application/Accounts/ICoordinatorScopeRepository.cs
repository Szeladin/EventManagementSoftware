using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Accounts;

public interface ICoordinatorScopeRepository
{
    Task<CoordinatorScope?> FindAsync(string userId, int id, CancellationToken ct = default);

    Task<bool> ExistsAsync(string userId, int editionId, int? mainEventId, int? unitId, CancellationToken ct = default);

    Task<IReadOnlyList<CoordinatorScope>> ListForAsync(string userId, CancellationToken ct = default);

    void Add(CoordinatorScope scope);

    void Remove(CoordinatorScope scope);
}