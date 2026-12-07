using UbbEvents.Application.Common;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Reservations;

[InternalOnly]
public sealed class SendReminders(IUnitOfWorkFactory units, ReservationEmails emails, TimeProvider time, AccessGuard guard)
{
    public async Task<int> ExecuteAsync(int limit, CancellationToken ct = default)
    {
        await guard.EnsureAsync<SendReminders>(ct);

        var today = time.Today();
        List<ReminderCandidate> due;
        await using (var read = await units.BeginAsync(ct))
        {
            due = [.. (await read.Reservations.ReminderCandidatesAsync(today, ct))
                .Where(c => ReservationRules.ReminderDue(c.Date, c.DaysBefore, time.LocalDay(c.CreatedAt), today))
                .Take(limit)];
        }

        var sent = 0;
        foreach (var candidate in due)
        {
            var queued = false;
            var result = await units.TransactionAsync(async work =>
            {
                queued = await QueueAsync(work, candidate.ReservationId, ct);
                return queued ? await work.SaveAsync(ct) : Result.Success;
            }, ct);
            if (queued && result.Succeeded)
            {
                sent++;
            }
        }

        return sent;
    }

    private async Task<bool> QueueAsync(IUnitOfWork work, int reservationId, CancellationToken ct)
    {
        if (await work.Reservations.FindAsync(reservationId, ct) is not { IsActive: true, ReminderSentAt: null, UserId: { } userId } reservation)
        {
            return false;
        }

        EmailReservationTerm term;
        if (reservation.SlotId is int slotId && await work.Reservations.FindSlotAsync(slotId, ct) is { Slot.IsCancelled: false } slot)
        {
            term = ReservationEmails.Term(slot, reservation);
        }
        else if (reservation.PathId is int pathId && await work.Reservations.FindPathAsync(pathId, ct) is { Path.IsActive: true } path)
        {
            term = ReservationEmails.ForPath(path, reservation.Places);
        }
        else
        {
            return false;
        }

        var now = time.GetUtcNow();
        reservation.MarkReminded(now);
        await emails.QueueAsync(work, userId, EmailKinds.ReservationReminder, term, null, now, ct);
        return true;
    }
}