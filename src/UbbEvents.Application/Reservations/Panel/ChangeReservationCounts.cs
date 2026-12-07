using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Application.Reservations;

[RequiresPermission(Permissions.ManageReservations)]
public sealed class ChangeReservationCounts(
    IUnitOfWorkFactory units, IRoleAccessProvider roles, ReservationEmails emails, IWaitlistSignal signal, AccessGuard guard,
    TimeProvider time)
{
    public async Task<Result> ExecuteAsync(ChangeCountsInput input, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<ChangeReservationCounts>(ct))!;
        var now = time.GetUtcNow();
        var note = Result.Try(() => Slot.NormalizeMessage(input.Note));
        if (!note.Succeeded)
        {
            return Result.Fail(note.Error!);
        }

        var result = await units.TransactionAsync(async work =>
        {
            var access = await PanelAccess.LoadAsync(work, roles, actor, ct);
            if (await PanelAccess.FindAsync(work, access, input.ReservationId, ct) is not { } booking)
            {
                return Result.Fail(AppErrors.NotFound);
            }

            if (booking.TargetCancelled)
            {
                return Result.Fail(booking.CancelledError);
            }

            var reservation = booking.Reservation;
            var changed = Result.Try(() => reservation.ChangeCounts(input.Participants, input.Guardians));
            if (!changed.Succeeded)
            {
                return Result.Fail(changed.Error!);
            }

            var delta = changed.Value;
            if (delta == 0)
            {
                return Result.Success;
            }

            if (delta > 0 && !await booking.TryTakeAsync(work, delta, ct))
            {
                return Result.Fail(AppErrors.NoPlaces);
            }

            if (delta < 0)
            {
                await booking.ReturnAsync(work, -delta, ct);
            }

            if (reservation.UserId is { } userId)
            {
                await emails.QueueAsync(work, userId, EmailKinds.ReservationChanged, booking.EmailTerm, note.Value, now, ct);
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