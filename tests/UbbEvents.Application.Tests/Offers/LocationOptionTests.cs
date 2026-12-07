using UbbEvents.Application.Offers;

namespace UbbEvents.Application.Tests.Offers;

public sealed class LocationOptionTests
{
    [Theory]
    [InlineData(30, 31, true)]
    [InlineData(30, 30, false)]
    [InlineData(30, 5, false)]
    [InlineData(30, null, false)]
    [InlineData(null, 500, false)]
    public void PlaceIsTooSmallOnlyWhenItsCapacityIsExceeded(int? capacity, int? participants, bool expected) =>
        Assert.Equal(expected, new LocationOption(1, "101", "Budynek", null, capacity).IsTooSmallFor(participants));
}
