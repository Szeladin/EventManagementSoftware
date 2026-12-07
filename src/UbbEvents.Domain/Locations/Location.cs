using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Locations;

public sealed class Location
{
    public const int NameMaxLength = 100;
    public const int MaxCapacity = 5000;

    private Location()
    {
    }

    public int Id { get; private set; }
    public LocationKind Kind { get; private set; }
    public int? BuildingId { get; private set; }
    public int? EditionId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public int? Capacity { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static Location CreatePermanent(int buildingId, string name, int? capacity)
    {
        var location = new Location { Kind = LocationKind.Permanent, BuildingId = buildingId };
        location.Update(name, capacity);
        return location;
    }

    public static Location CreateTemporary(int editionId, string name, int? capacity)
    {
        var location = new Location { Kind = LocationKind.Temporary, EditionId = editionId };
        location.Update(name, capacity);
        return location;
    }

    public void Update(string name, int? capacity)
    {
        if (capacity is < 1 or > MaxCapacity)
        {
            throw new DomainException(DomainErrors.ValueOutOfRange);
        }

        Name = Text.Required(name, NameMaxLength);
        Capacity = capacity;
    }

    public void SetActive(bool active) => IsActive = active;
}
