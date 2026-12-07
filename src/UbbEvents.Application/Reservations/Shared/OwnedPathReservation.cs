using UbbEvents.Application.Persistence;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Reservations;

internal static class OwnedPathReservation
{
    public static async Task<(Reservation Reservation, PathToReserve Found, Edition Edition)?> FindAsync(
        IUnitOfWork work, string userId, int reservationId, CancellationToken ct)
    {
        if (await work.Reservations.FindAsync(reservationId, ct) is not { PathId: int pathId } reservation
            || reservation.UserId != userId
            || await work.Reservations.FindPathAsync(pathId, ct) is not { } found
            || await work.Editions.FindByMainEventAsync(found.Path.MainEventId, ct) is not { } edition)
        {
            return null;
        }

        return (reservation, found, edition);
    }
}