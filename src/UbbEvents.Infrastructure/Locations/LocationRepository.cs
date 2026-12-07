using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Locations;
using UbbEvents.Domain.Locations;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Locations;

public sealed class LocationRepository(AppDbContext db) : ILocationRepository
{
    public Task<Location?> FindPermanentAsync(int id, CancellationToken ct = default) =>
        db.Locations.FirstOrDefaultAsync(l => l.Id == id && l.Kind == LocationKind.Permanent, ct);

    public Task<Location?> FindInBuildingAsync(int buildingId, int id, CancellationToken ct = default) =>
        db.Locations.FirstOrDefaultAsync(l => l.Id == id && l.BuildingId == buildingId, ct);

    public Task<bool> NameTakenInBuildingAsync(int buildingId, string name, int? exceptId, CancellationToken ct = default) =>
        db.Locations.AnyAsync(l => l.BuildingId == buildingId && l.Name == name && l.Id != (exceptId ?? 0), ct);

    public Task<Location?> FindTemporaryAsync(int editionId, int id, CancellationToken ct = default) =>
        db.Locations.FirstOrDefaultAsync(l => l.Id == id && l.EditionId == editionId, ct);

    public Task<bool> NameTakenInEditionAsync(int editionId, string name, int? exceptId, CancellationToken ct = default) =>
        db.Locations.AnyAsync(l => l.EditionId == editionId && l.Name == name && l.Id != (exceptId ?? 0), ct);

    public void Add(Location location) => db.Add(location);

    public void Remove(Location location) => db.Remove(location);
}