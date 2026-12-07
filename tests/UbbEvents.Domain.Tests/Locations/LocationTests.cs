using UbbEvents.Domain.Common;
using UbbEvents.Domain.Locations;

namespace UbbEvents.Domain.Tests.Locations;

public class LocationTests
{
    [Fact]
    public void CreatePermanentBelongsToBuilding()
    {
        var location = Location.CreatePermanent(3, "Sala B-105", 30);

        Assert.Equal(LocationKind.Permanent, location.Kind);
        Assert.Equal(3, location.BuildingId);
        Assert.Null(location.EditionId);
        Assert.Equal(30, location.Capacity);
        Assert.True(location.IsActive);
    }

    [Fact]
    public void CreateTemporaryBelongsToEdition()
    {
        var location = Location.CreateTemporary(7, "Namiot B", null);

        Assert.Equal(LocationKind.Temporary, location.Kind);
        Assert.Equal(7, location.EditionId);
        Assert.Null(location.BuildingId);
        Assert.Null(location.Capacity);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(Location.MaxCapacity + 1)]
    public void UpdateRejectsCapacityOutOfRange(int capacity)
    {
        var location = Location.CreatePermanent(3, "Sala B-105", 30);

        var ex = Assert.Throws<DomainException>(() => location.Update("Sala B-105", capacity));

        Assert.Equal(DomainErrors.ValueOutOfRange, ex.Code);
        Assert.Equal(30, location.Capacity);
    }

    [Fact]
    public void UpdateRequiresName()
    {
        var location = Location.CreatePermanent(3, "Sala B-105", 30);

        var ex = Assert.Throws<DomainException>(() => location.Update(" ", 30));

        Assert.Equal(DomainErrors.NameRequired, ex.Code);
    }
}
