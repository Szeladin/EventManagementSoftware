using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Locations;
using UbbEvents.Domain.Locations;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Locations;

public sealed class BuildingRepository(AppDbContext db) : IBuildingRepository
{
    public Task<Building?> FindAsync(int id, CancellationToken ct = default) =>
        db.Buildings.FirstOrDefaultAsync(b => b.Id == id, ct);

    public Task<bool> ExistsAsync(int id, CancellationToken ct = default) => db.Buildings.AnyAsync(b => b.Id == id, ct);

    public Task<bool> NameTakenAsync(string name, int? exceptId, CancellationToken ct = default) =>
        db.Buildings.AnyAsync(b => b.Name == name && b.Id != (exceptId ?? 0), ct);

    public void Add(Building building) => db.Add(building);

    public void Remove(Building building) => db.Remove(building);
}