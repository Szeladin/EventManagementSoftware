using UbbEvents.Application.Persistence;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Reservations;

internal static class OwnedReservation
{
    public static async Task<(Reservation Reservation, SlotToReserve Found, Edition Edition)?> FindAsync(
        IUnitOfWork work, string userId, int reservationId, CancellationToken ct)
    {
        if (await work.Reservations.FindAsync(reservationId, ct) is not { SlotId: int slotId } reservation
            || reservation.UserId != userId
            || await work.Reservations.FindSlotAsync(slotId, ct) is not { } found
            || await work.Editions.FindByMainEventAsync(found.MainEventId, ct) is not { } edition)
        {
            return null;
        }

        return (reservation, found, edition);
    }
}