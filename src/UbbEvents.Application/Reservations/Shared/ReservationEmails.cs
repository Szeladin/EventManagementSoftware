using UbbEvents.Application.Accounts;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Schedule;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Reservations;

public sealed class ReservationEmails(IAccountIdentity identity, IEmailComposer composer, IReservationLinks links)
{
    public static EmailReservationTerm Term(SlotToReserve found, Reservation reservation) => Term(found, reservation.Places);

    public static EmailReservationTerm Term(SlotToReserve found, int places) =>
        new(found.Title, null, found.Slot.Date, found.Slot.StartTime, found.Slot.EndTime, found.Place, places);

    public static EmailReservationTerm ForPath(PathToReserve found, int places) =>
        new(found.Path.NamePl, found.Path.NameEn, found.Path.Date, found.Start ?? default, found.End ?? default,
            found.Path.MeetingPoint ?? "", places);

    public async Task QueueAsync(
        IUnitOfWork work, string userId, string kind, EmailReservationTerm term, string? quote, DateTimeOffset now, CancellationToken ct)
    {
        if (await identity.FindAsync(userId, ct) is not { } account)
        {
            return;
        }

        var recipient = new EmailRecipient(account.Email, account.FirstName, account.LastName, account.Language);
        var message = await composer.ComposeAsync(
            new EmailRequest(recipient, kind, links.MyReservations(), Quote: quote, Reservation: term), ct);
        work.Emails.Enqueue(message, now);
    }
}