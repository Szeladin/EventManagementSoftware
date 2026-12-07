using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Reservations;

[SignedIn]
public sealed class CancelReservation(
    IUnitOfWorkFactory units, ReservationEmails emails, IWaitlistSignal signal, AccessGuard guard, TimeProvider time)
{
    public async Task<Result> ExecuteAsync(int reservationId, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<CancelReservation>(ct);
        var now = time.GetUtcNow();

        var result = await units.TransactionAsync(async work =>
        {
            if (await OwnedReservation.FindAsync(work, userId, reservationId, ct) is not var (reservation, found, edition))
            {
                return Result.Fail(AppErrors.NotFound);
            }

            var cancelled = Result.Try(() => reservation.CancelByOwner(found.Slot, edition.ChangeDeadlineDays, time.LocalNow(), now));
            if (!cancelled.Succeeded)
            {
                return cancelled;
            }

            if (!found.Slot.IsCancelled)
            {
                await work.Reservations.ReturnSlotPlacesAsync(found.Slot.Id, reservation.Places, ct);
            }

            await emails.QueueAsync(work, userId, EmailKinds.ReservationCancelled, ReservationEmails.Term(found, reservation), null, now, ct);
            return await work.SaveAsync(ct);
        }, ct);

        if (result.Succeeded)
        {
            signal.PlacesFreed();
        }

        return result;
    }
}