using UbbEvents.Application.Notifications;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Reservations;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Application.Schedule;

public sealed class ReservationTermEmails(ReservationEmails emails)
{
    public async Task QueueMovedAsync(
        IUnitOfWork work, Slot slot, string title, string place, TermLine previous, IReadOnlyList<Reservation> affected,
        string? note, DateTimeOffset now, CancellationToken ct)
    {
        var quote = Slot.NormalizeMessage(note);
        foreach (var reservation in affected)
        {
            if (previous.Date != slot.Date)
            {
                reservation.ResetReminder();
            }

            var term = new EmailReservationTerm(
                title, null, slot.Date, slot.StartTime, slot.EndTime, place, reservation.Places, Previous: previous);
            await QueueAsync(work, reservation.UserId, EmailKinds.TermMoved, term, quote, now, ct);
        }
    }

    public async Task QueueCancelledAsync(
        IUnitOfWork work, Slot slot, string title, string place, IReadOnlyList<Reservation> affected, IReadOnlyList<PathWithTerms> paths,
        DateTimeOffset now, CancellationToken ct)
    {
        var byId = paths.ToDictionary(p => p.Path.Id, p => p.Path);
        foreach (var reservation in affected)
        {
            if (reservation.PathId is int pathId)
            {
                var path = byId[pathId];
                var term = new EmailReservationTerm(
                    path.NamePl, path.NameEn, path.Date, slot.StartTime, slot.EndTime, place, reservation.Places, Detail: title);
                await QueueAsync(work, reservation.UserId, EmailKinds.PathTermCancelled, term, slot.CancellationMessage, now, ct);
            }
            else
            {
                reservation.Cancel(byOrganizer: true, slot.CancellationMessage, now);
                var term = new EmailReservationTerm(title, null, slot.Date, slot.StartTime, slot.EndTime, place, reservation.Places);
                await QueueAsync(
                    work, reservation.UserId, EmailKinds.ReservationCancelledByOrganizer, term, slot.CancellationMessage, now, ct);
            }
        }
    }

    private Task QueueAsync(
        IUnitOfWork work, string? userId, string kind, EmailReservationTerm term, string? note, DateTimeOffset now, CancellationToken ct) =>
        userId is null ? Task.CompletedTask : emails.QueueAsync(work, userId, kind, term, note, now, ct);
}