using UbbEvents.Domain.Accounts;

namespace UbbEvents.Domain.Registrations;

public static class ReservationAccess
{
    public static MainEventAccess From(
        IEnumerable<RoleAccess> roles, bool sessionHasTwoFactor, IEnumerable<CoordinatorScope> scopes) =>
        MainEventAccess.From(roles, Permissions.ManageReservations, sessionHasTwoFactor, scopes);
}