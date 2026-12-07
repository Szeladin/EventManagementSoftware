using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Accounts;
using UbbEvents.Domain.Editions;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Accounts;

public sealed class CoordinatorScopeQueries(IDbContextFactory<AppDbContext> factory) : ICoordinatorScopeQueries
{
    public async Task<IReadOnlyList<CoordinatorScopeItem>> ListAsync(string userId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);

        var events = await (
            from scope in db.CoordinatorScopes.AsNoTracking()
            join mainEvent in db.Set<MainEvent>() on scope.MainEventId equals mainEvent.Id
            join edition in db.Editions on mainEvent.EditionId equals edition.Id
            where scope.UserId == userId
            select new { scope.Id, Edition = edition, TargetPl = mainEvent.NamePl, TargetEn = mainEvent.NameEn, IsUnit = false })
            .ToListAsync(ct);

        var units = await (
            from scope in db.CoordinatorScopes.AsNoTracking()
            join unit in db.Units on scope.UnitId equals unit.Id
            join edition in db.Editions on scope.EditionId equals edition.Id
            where scope.UserId == userId
            select new { scope.Id, Edition = edition, TargetPl = unit.NamePl, TargetEn = unit.NameEn, IsUnit = true })
            .ToListAsync(ct);

        return [.. events.Concat(units)
            .OrderByDescending(s => s.Edition.StartDate).ThenBy(s => s.IsUnit).ThenBy(s => s.TargetPl)
            .Select(s => new CoordinatorScopeItem(s.Id, s.Edition.Id, s.Edition.NamePl, s.Edition.NameEn, s.IsUnit, s.TargetPl, s.TargetEn))];
    }
}