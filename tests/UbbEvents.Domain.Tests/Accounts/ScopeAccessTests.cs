using UbbEvents.Domain.Accounts;

namespace UbbEvents.Domain.Tests.Accounts;

public class ScopeAccessTests
{
    private static RoleAccess Planner(string name, bool twoFactor, bool scoped) =>
        RoleAccess.Create(name, twoFactor, scoped, [Permissions.PlanSchedule]);

    [Fact]
    public void ForMainEventStoresOnlyMainEvent()
    {
        var scope = CoordinatorScope.ForMainEvent("u1", 5);

        Assert.Equal("u1", scope.UserId);
        Assert.Equal(5, scope.MainEventId);
        Assert.Null(scope.EditionId);
        Assert.Null(scope.UnitId);
    }

    [Fact]
    public void ForUnitStoresEditionAndUnit()
    {
        var scope = CoordinatorScope.ForUnit("u1", 2, 9);

        Assert.Equal(2, scope.EditionId);
        Assert.Equal(9, scope.UnitId);
        Assert.Null(scope.MainEventId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void ScopeRequiresUserId(string? userId)
    {
        Assert.ThrowsAny<ArgumentException>(() => CoordinatorScope.ForMainEvent(userId!, 5));
    }

    [Fact]
    public void RoleWithoutScopeCoversEveryMainEvent()
    {
        var access = MainEventAccess.From(
            [Planner("Planista", false, scoped: false)], Permissions.PlanSchedule, sessionHasTwoFactor: false, []);

        Assert.True(access.Everywhere);
        Assert.True(access.Covers(123));
    }

    [Fact]
    public void ScopedRoleCoversOnlyAssignedMainEvents()
    {
        var scopes = new[] { CoordinatorScope.ForMainEvent("u1", 5), CoordinatorScope.ForUnit("u1", 2, 6) };

        var access = MainEventAccess.From(
            [Planner("Koordynator", false, scoped: true)], Permissions.PlanSchedule, sessionHasTwoFactor: false, scopes);

        Assert.False(access.Everywhere);
        Assert.True(access.InScope);
        Assert.True(access.Covers(5));
        Assert.False(access.Covers(6));
    }

    [Fact]
    public void TwoFactorRoleGivesNothingWithoutTwoFactorSession()
    {
        var roles = new[] { Planner("Planista", true, scoped: false) };

        Assert.False(MainEventAccess.From(roles, Permissions.PlanSchedule, sessionHasTwoFactor: false, []).HasAny);
        Assert.True(MainEventAccess.From(roles, Permissions.PlanSchedule, sessionHasTwoFactor: true, []).HasAny);
    }

    [Fact]
    public void RoleWithoutThePermissionGivesNothing()
    {
        var access = MainEventAccess.From(
            [Planner("Planista", false, scoped: false)], Permissions.DecideOffers, sessionHasTwoFactor: true, []);

        Assert.False(access.HasAny);
        Assert.False(access.Covers(5));
    }
}