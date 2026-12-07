using UbbEvents.Domain.Accounts;

namespace UbbEvents.Domain.Schedule;

public static class ScheduleAccess
{
    public static MainEventAccess From(
        IEnumerable<RoleAccess> roles, bool sessionHasTwoFactor, IEnumerable<CoordinatorScope> scopes) =>
        MainEventAccess.From(roles, Permissions.PlanSchedule, sessionHasTwoFactor, scopes);
}