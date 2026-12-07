using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Common;

namespace UbbEvents.Application.Reservations;

[SignedIn]
public sealed class ChangeReservation(IUnitOfWorkFactory units, IWaitlistSignal signal, AccessGuard guard, TimeProvider time)
{
    public async Task<Result> ExecuteAsync(ChangeReservationInput input, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<ChangeReservation>(ct);

        var result = await units.TransactionAsync(async work =>
        {
            if (await OwnedReservation.FindAsync(work, userId, input.ReservationId, ct) is not var (reservation, found, edition))
            {
                return Result.Fail(AppErrors.NotFound);
            }

            if (await work.Accounts.FindAsync(userId, ct) is not { IsBlocked: false })
            {
                return Result.Fail(DomainErrors.AccountBlocked);
            }

            var changed = Result.Try(() => reservation.ChangeByOwner(input.Details, found.Slot, edition, time.LocalNow()));
            if (!changed.Succeeded)
            {
                return Result.Fail(changed.Error!);
            }

            var delta = changed.Value;
            if (delta > 0 && !await work.Reservations.TryTakeSlotPlacesAsync(found.Slot.Id, delta, ct))
            {
                return Result.Fail(AppErrors.NoPlaces);
            }

            if (delta < 0)
            {
                await work.Reservations.ReturnSlotPlacesAsync(found.Slot.Id, -delta, ct);
            }

            return await work.SaveAsync(ct);
        }, ct);

        if (result.Succeeded)
        {
            signal.PlacesFreed();
        }

        return result;
    }
}