namespace UbbEvents.Application.Locations;

public sealed record BuildingItem(int Id, string Name, string? Address, bool IsActive, int RoomCount);

public sealed record RoomItem(int Id, int BuildingId, string Name, int? Capacity, bool IsActive);

public sealed record BuildingInput(int? Id, string Name, string? Address);

public sealed record RoomInput(int BuildingId, int? Id, string Name, int? Capacity);

public sealed record TemporaryLocationItem(int Id, int EditionId, string Name, int? Capacity, bool IsActive);

public sealed record TemporaryLocationInput(int EditionId, int? Id, string Name, int? Capacity);