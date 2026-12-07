using UbbEvents.Application.Accounts;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Tests.Persistence;

public sealed class FakeScopeRepository : ICoordinatorScopeRepository
{
    private readonly Dictionary<int, CoordinatorScope> stored = [];

    public List<CoordinatorScope> Added { get; } = [];

    public List<CoordinatorScope> Removed { get; } = [];

    public CoordinatorScope Store(int id, CoordinatorScope scope) => stored[id] = scope;

    public Task<CoordinatorScope?> FindAsync(string userId, int id, CancellationToken ct = default) =>
        Task.FromResult(stored.TryGetValue(id, out var scope) && scope.UserId == userId ? scope : null);

    public Task<bool> ExistsAsync(string userId, int editionId, int? mainEventId, int? unitId, CancellationToken ct = default) =>
        Task.FromResult(stored.Values.Concat(Added).Any(s => s.UserId == userId && (mainEventId is int eventId
            ? s.MainEventId == eventId
            : s.EditionId == editionId && s.UnitId == unitId)));

    public Task<IReadOnlyList<CoordinatorScope>> ListForAsync(string userId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<CoordinatorScope>>([.. stored.Values.Where(s => s.UserId == userId)]);
    public void Add(CoordinatorScope scope) => Added.Add(scope);

    public void Remove(CoordinatorScope scope) => Removed.Add(scope);
}