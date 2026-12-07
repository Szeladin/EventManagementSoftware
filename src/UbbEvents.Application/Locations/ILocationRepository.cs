using UbbEvents.Domain.Locations;

namespace UbbEvents.Application.Locations;

public interface ILocationRepository
{
    Task<Location?> FindPermanentAsync(int id, CancellationToken ct = default);

    Task<Location?> FindInBuildingAsync(int buildingId, int id, CancellationToken ct = default);

    Task<bool> NameTakenInBuildingAsync(int buildingId, string name, int? exceptId, CancellationToken ct = default);

    Task<Location?> FindTemporaryAsync(int editionId, int id, CancellationToken ct = default);

    Task<bool> NameTakenInEditionAsync(int editionId, string name, int? exceptId, CancellationToken ct = default);

    void Add(Location location);

    void Remove(Location location);
}