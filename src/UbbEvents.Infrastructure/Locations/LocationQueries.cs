using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Locations;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Locations;

public sealed class LocationQueries(IDbContextFactory<AppDbContext> factory) : ILocationQueries
{
    public async Task<IReadOnlyList<BuildingItem>> ListBuildingsAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Buildings.AsNoTracking()
            .OrderBy(b => b.Name)
            .Select(b => new BuildingItem(b.Id, b.Name, b.Address, b.IsActive, db.Locations.Count(l => l.BuildingId == b.Id)))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<RoomItem>> ListRoomsAsync(int buildingId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Locations.AsNoTracking()
            .Where(l => l.BuildingId == buildingId)
            .OrderBy(l => l.Name)
            .Select(l => new RoomItem(l.Id, buildingId, l.Name, l.Capacity, l.IsActive))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<TemporaryLocationItem>> ListTemporaryAsync(int editionId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Locations.AsNoTracking()
            .Where(l => l.EditionId == editionId)
            .OrderBy(l => l.Name)
            .Select(l => new TemporaryLocationItem(l.Id, editionId, l.Name, l.Capacity, l.IsActive))
            .ToListAsync(ct);
    }
}