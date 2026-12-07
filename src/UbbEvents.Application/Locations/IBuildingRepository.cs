using UbbEvents.Domain.Locations;

namespace UbbEvents.Application.Locations;

public interface IBuildingRepository
{
    Task<Building?> FindAsync(int id, CancellationToken ct = default);

    Task<bool> ExistsAsync(int id, CancellationToken ct = default);

    Task<bool> NameTakenAsync(string name, int? exceptId, CancellationToken ct = default);

    void Add(Building building);

    void Remove(Building building);
}