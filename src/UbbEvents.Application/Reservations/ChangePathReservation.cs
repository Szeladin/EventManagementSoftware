using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Common;

namespace UbbEvents.Application.Reservations;

[SignedIn]
public sealed class ChangePathReservation(IUnitOfWorkFactory units, IWaitlistSignal signal, AccessGuard guard, TimeProvider time)
{
    public async Task<Result> ExecuteAsync(ChangePathReservationInput input, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<ChangePathReservation>(ct);

        var result = await units.TransactionAsync(async work =>
        {
            if (await OwnedPathReservation.FindAsync(work, userId, input.ReservationId, ct) is not var (reservation, found, edition))
            {
                return Result.Fail(AppErrors.NotFound);
            }

            if (await work.Accounts.FindAsync(userId, ct) is not { IsBlocked: false })
            {
                return Result.Fail(DomainErrors.AccountBlocked);
            }

            var changed = Result.Try(() => reservation.ChangeByOwner(input.Details, found.Path, found.Start, edition, time.LocalNow()));
            if (!changed.Succeeded)
            {
                return Result.Fail(changed.Error!);
            }

            var delta = changed.Value;
            if (delta > 0
                && !await work.Reservations.TryTakePathPlacesAsync(found.Path.Id, delta, firstBooking: false, found.CountingSlots, ct))
            {
                return Result.Fail(AppErrors.NoPlaces);
            }

            if (delta < 0)
            {
                await work.Reservations.ReturnPathPlacesAsync(found.Path.Id, -delta, found.CountingSlots, ct);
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