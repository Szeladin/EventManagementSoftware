using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Reservations;

[RequiresPermission(Permissions.ManageReservations)]
public sealed class CancelReservationByOrganizer(
    IUnitOfWorkFactory units, IRoleAccessProvider roles, ReservationEmails emails, IWaitlistSignal signal, AccessGuard guard,
    TimeProvider time)
{
    public async Task<Result> ExecuteAsync(OrganizerCancelInput input, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<CancelReservationByOrganizer>(ct))!;
        var now = time.GetUtcNow();

        var result = await units.TransactionAsync(async work =>
        {
            var access = await PanelAccess.LoadAsync(work, roles, actor, ct);
            if (await PanelAccess.FindAsync(work, access, input.ReservationId, ct) is not { } booking)
            {
                return Result.Fail(AppErrors.NotFound);
            }

            var reservation = booking.Reservation;
            var cancelled = Result.Try(() => reservation.Cancel(byOrganizer: true, input.Note, now));
            if (!cancelled.Succeeded)
            {
                return cancelled;
            }

            if (!booking.TargetCancelled)
            {
                await booking.ReturnAsync(work, reservation.Places, ct);
            }

            if (reservation.UserId is { } userId)
            {
                await emails.QueueAsync(
                    work, userId, EmailKinds.ReservationCancelledByOrganizer, booking.EmailTerm, reservation.CancellationNote, now, ct);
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