using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Reservations;
using UbbEvents.Application.Schedule;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Paths;

[RequiresPermission(Permissions.PlanSchedule)]
public sealed class CancelPath(
    IUnitOfWorkFactory units, IRoleAccessProvider roles, ReservationEmails emails, IWaitlistSignal signal, AccessGuard guard,
    TimeProvider time)
{
    public async Task<Result> ExecuteAsync(int pathId, string? message, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<CancelPath>(ct))!;
        var access = await PlanAccess.LoadAsync(units, roles, actor, ct);
        var now = time.GetUtcNow();

        var result = await units.TransactionAsync(async work =>
        {
            if (await PathTarget.FindAsync(work, access, pathId, ct) is not { } path)
            {
                return Result.Fail(AppErrors.NotFound);
            }

            var cancelled = Result.Try(() => path.Cancel(message));
            if (!cancelled.Succeeded)
            {
                return cancelled;
            }

            var reservations = await work.Reservations.ActiveOnPathAsync(pathId, ct);
            if (reservations.Count == 0)
            {
                return await work.SaveAsync(ct);
            }

            var found = (await work.Reservations.FindPathAsync(pathId, ct))!;
            var places = 0;
            foreach (var reservation in reservations)
            {
                reservation.Cancel(byOrganizer: true, path.CancellationMessage, now);
                places += reservation.Places;
                if (reservation.UserId is { } userId)
                {
                    await emails.QueueAsync(
                        work, userId, EmailKinds.ReservationCancelledByOrganizer, ReservationEmails.ForPath(found, reservation.Places),
                        path.CancellationMessage, now, ct);
                }
            }

            var saved = await work.SaveAsync(ct);
            if (!saved.Succeeded)
            {
                return saved;
            }

            await work.Reservations.ReturnPathPlacesAsync(pathId, places, found.CountingSlots, ct);
            return Result.Success;
        }, ct);

        if (result.Succeeded)
        {
            signal.PlacesFreed();
        }

        return result;
    }
}