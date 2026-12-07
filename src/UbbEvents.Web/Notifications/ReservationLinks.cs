using UbbEvents.Application.Schedule;

namespace UbbEvents.Web.Notifications;

public sealed class ReservationLinks(AppLinks links) : IReservationLinks
{
    public string MyReservations() => links.To("reservations");
}