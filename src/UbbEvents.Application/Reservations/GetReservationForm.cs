using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Reservations;

[SignedIn]
public sealed class GetReservationForm(IUnitOfWorkFactory units, AccessGuard guard, TimeProvider time)
{
    public async Task<ReservationForm?> ExecuteAsync(int slotId, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<GetReservationForm>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Accounts.FindAsync(userId, ct) is not { } account
            || await work.Reservations.FindSlotAsync(slotId, ct) is not { } found
            || await work.Editions.FindByMainEventAsync(found.MainEventId, ct) is not { IsPublished: true } edition)
        {
            return null;
        }

        var slot = found.Slot;
        var waiting = await work.Waitlist.WaitingForSlotAsync(slot.Id, ct);
        var place = waiting.Select((entry, index) => (entry.UserId, Position: index + 1)).FirstOrDefault(e => e.UserId == userId).Position;
        var kinds = await work.Reservations.HasActivePrivateOnSlotAsync(userId, slot.Id, ct)
            ? slot.AllowedKinds.Without(ReservationKind.Private)
            : slot.AllowedKinds;
        var blocker = account.IsBlocked ? ReserveBlocker.AccountBlocked
            : !slot.AcceptsReservations ? ReserveBlocker.NotReservable
            : !ReservationRules.CanReserve(edition, slot.Date, slot.StartTime, time.LocalNow()) ? ReserveBlocker.Closed
            : kinds == ReservationKinds.None ? ReserveBlocker.PrivateReserved
            : slot.FreePlaces == 0 ? ReserveBlocker.Full
            : ReserveBlocker.None;

        return new ReservationForm(
            slot.Id,
            slot.OfferId,
            found.Title,
            slot.Date,
            slot.StartTime,
            slot.EndTime,
            found.Place,
            slot.Capacity ?? 0,
            slot.FreePlaces,
            kinds,
            await work.Reservations.CountActiveAsync(userId, slot.Id, ct),
            ReservationRules.LastChangeDay(slot.Date, edition.ChangeDeadlineDays),
            blocker,
            place > 0 ? place : null);
    }
}