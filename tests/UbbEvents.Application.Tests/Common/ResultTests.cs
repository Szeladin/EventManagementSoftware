using UbbEvents.Application.Common;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Locations;

namespace UbbEvents.Application.Tests.Common;

public class ResultTests
{
    [Fact]
    public void TrySucceedsWhenRuleHolds()
    {
        var building = Building.Create("Budynek L", null);

        var result = Result.Try(() => building.Update("Budynek L1", null));

        Assert.True(result.Succeeded);
        Assert.Null(result.Error);
        Assert.Equal("Budynek L1", building.Name);
    }

    [Fact]
    public void TryTurnsBrokenRuleIntoErrorCode()
    {
        var building = Building.Create("Budynek L", null);

        var result = Result.Try(() => building.Update(" ", null));

        Assert.False(result.Succeeded);
        Assert.Equal(DomainErrors.NameRequired, result.Error);
    }

    [Fact]
    public void TryWithValueReturnsCreatedObject()
    {
        var result = Result.Try(() => Building.Create("Budynek L", null));

        Assert.True(result.Succeeded);
        Assert.Equal("Budynek L", result.Value!.Name);
    }

    [Fact]
    public void TryWithValueReturnsErrorCodeWithoutValue()
    {
        var result = Result.Try(() => Building.Create(" ", null));

        Assert.Equal(DomainErrors.NameRequired, result.Error);
        Assert.Null(result.Value);
    }

    [Fact]
    public void TryDoesNotHideProgrammingErrors()
    {
        Assert.Throws<InvalidOperationException>(() => Result.Try(() => throw new InvalidOperationException()));
    }
}