using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Domain.Tests.Registrations;

public class ReservationAccessTests
{
    private static readonly CoordinatorScope[] Scopes = [CoordinatorScope.ForMainEvent("u1", 10)];

    [Fact]
    public void ScopedRoleCoversOnlyAssignedEvents()
    {
        var role = RoleAccess.Create("Obsługa", requiresTwoFactor: false, isScoped: true, [Permissions.ManageReservations]);

        var access = ReservationAccess.From([role], sessionHasTwoFactor: false, Scopes);

        Assert.True(access.Covers(10));
        Assert.False(access.Covers(11));
    }

    [Fact]
    public void PlanningPermissionDoesNotGiveReservationAccess()
    {
        var role = RoleAccess.Create("Planista", requiresTwoFactor: false, isScoped: false, [Permissions.PlanSchedule]);

        Assert.False(ReservationAccess.From([role], sessionHasTwoFactor: false, Scopes).HasAny);
    }

    [Fact]
    public void RoleNeedingTwoFactorWorksOnlyWithIt()
    {
        var role = RoleAccess.Create("Obsługa", requiresTwoFactor: true, isScoped: false, [Permissions.ManageReservations]);

        Assert.False(ReservationAccess.From([role], sessionHasTwoFactor: false, []).HasAny);
        Assert.True(ReservationAccess.From([role], sessionHasTwoFactor: true, []).Covers(99));
    }
}