using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Accounts;
using UbbEvents.Domain.Accounts;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Accounts;

public sealed class CoordinatorScopeRepository(AppDbContext db) : ICoordinatorScopeRepository
{
    public Task<CoordinatorScope?> FindAsync(string userId, int id, CancellationToken ct = default) =>
        db.CoordinatorScopes.FirstOrDefaultAsync(s => s.Id == id && s.UserId == userId, ct);

    public Task<bool> ExistsAsync(string userId, int editionId, int? mainEventId, int? unitId, CancellationToken ct = default) =>
        mainEventId is int eventId
            ? db.CoordinatorScopes.AnyAsync(s => s.UserId == userId && s.MainEventId == eventId, ct)
            : db.CoordinatorScopes.AnyAsync(s => s.UserId == userId && s.EditionId == editionId && s.UnitId == unitId, ct);

    public async Task<IReadOnlyList<CoordinatorScope>> ListForAsync(string userId, CancellationToken ct = default) =>
    await db.CoordinatorScopes.Where(s => s.UserId == userId).ToListAsync(ct);
    public void Add(CoordinatorScope scope) => db.Add(scope);

    public void Remove(CoordinatorScope scope) => db.Remove(scope);
}