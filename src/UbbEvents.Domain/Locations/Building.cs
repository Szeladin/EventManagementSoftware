using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Locations;

public sealed class Building
{
    public const int NameMaxLength = 100;
    public const int AddressMaxLength = 200;

    private Building()
    {
    }

    public int Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Address { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static Building Create(string name, string? address)
    {
        var building = new Building();
        building.Update(name, address);
        return building;
    }

    public void Update(string name, string? address)
    {
        Name = Text.Required(name, NameMaxLength);
        Address = Text.Optional(address, AddressMaxLength);
    }

    public void SetActive(bool active) => IsActive = active;
}