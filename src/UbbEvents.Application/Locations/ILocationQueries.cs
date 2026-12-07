namespace UbbEvents.Application.Locations;

public interface ILocationQueries
{
    Task<IReadOnlyList<BuildingItem>> ListBuildingsAsync(CancellationToken ct = default);

    Task<IReadOnlyList<RoomItem>> ListRoomsAsync(int buildingId, CancellationToken ct = default);

    Task<IReadOnlyList<TemporaryLocationItem>> ListTemporaryAsync(int editionId, CancellationToken ct = default);
}