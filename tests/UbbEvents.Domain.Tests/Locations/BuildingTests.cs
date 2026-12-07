using UbbEvents.Domain.Common;
using UbbEvents.Domain.Locations;

namespace UbbEvents.Domain.Tests.Locations;

public class BuildingTests
{
    [Fact]
    public void CreateTrimsNameAndStartsActive()
    {
        var building = Building.Create("  Budynek L  ", null);

        Assert.Equal("Budynek L", building.Name);
        Assert.Null(building.Address);
        Assert.True(building.IsActive);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void CreateRequiresName(string? name)
    {
        var ex = Assert.Throws<DomainException>(() => Building.Create(name!, null));

        Assert.Equal(DomainErrors.NameRequired, ex.Code);
    }

    [Fact]
    public void UpdateRejectsTooLongName()
    {
        var building = Building.Create("Budynek L", null);
        var tooLong = new string('a', Building.NameMaxLength + 1);

        var ex = Assert.Throws<DomainException>(() => building.Update(tooLong, null));

        Assert.Equal(DomainErrors.TextTooLong, ex.Code);
        Assert.Equal("Budynek L", building.Name);
    }

    [Fact]
    public void UpdateTurnsBlankAddressIntoNull()
    {
        var building = Building.Create("Budynek L", "Willowa 2");

        building.Update("Budynek L", "  ");

        Assert.Null(building.Address);
    }

    [Fact]
    public void SetActiveHidesBuilding()
    {
        var building = Building.Create("Budynek L", null);

        building.SetActive(false);

        Assert.False(building.IsActive);
    }
}
