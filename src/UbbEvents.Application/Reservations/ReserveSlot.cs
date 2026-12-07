using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Privacy;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Privacy;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Reservations;

[SignedIn]
public sealed class ReserveSlot(
    IUnitOfWorkFactory units, IPrivacyClauses clauses, ReservationEmails emails, AccessGuard guard, TimeProvider time)
{
    public async Task<Result<int>> ExecuteAsync(ReserveSlotInput input, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<ReserveSlot>(ct);
        if (!input.ClauseAccepted)
        {
            return Result.Fail<int>(AppErrors.ClauseRequired);
        }

        var now = time.GetUtcNow();
        var clause = PrivacyClauseVersion.Current(await clauses.ListVersionsAsync(ct), time.Today());
        var reservationId = 0;
        var result = await units.TransactionAsync(async work =>
        {
            if (await work.Accounts.FindAsync(userId, ct) is not { } account
                || await work.Reservations.FindSlotAsync(input.SlotId, ct) is not { } found
                || await work.Editions.FindByMainEventAsync(found.MainEventId, ct) is not { } edition)
            {
                return Result.Fail(AppErrors.NotFound);
            }

            var booked = Result.Try(() => Reservation.Book(account, found.Slot, edition, input.Details, time.LocalNow(), now));
            if (!booked.Succeeded)
            {
                return Result.Fail(booked.Error!);
            }

            var reservation = booked.Value!;
            if (!await work.Reservations.TryTakeSlotPlacesAsync(found.Slot.Id, reservation.Places, ct))
            {
                return Result.Fail(AppErrors.NoPlaces);
            }

            if (reservation.Kind == ReservationKind.Private
                && await work.Reservations.HasActivePrivateOnSlotAsync(userId, found.Slot.Id, ct))
            {
                return Result.Fail(AppErrors.PrivateReservationExists);
            }

            work.Reservations.Add(reservation);
            (await work.Waitlist.FindWaitingAsync(userId, input.SlotId, ct))?.Leave(now);
            var saved = await work.SaveAsync(ct);
            if (!saved.Succeeded)
            {
                return saved;
            }

            if (clause is not null)
            {
                work.Consents.Add(Consent.ForReservation(userId, clause.Id, reservation.Id, now));
            }

            await emails.QueueAsync(work, userId, EmailKinds.ReservationConfirmed, ReservationEmails.Term(found, reservation), null, now, ct);
            reservationId = reservation.Id;
            return await work.SaveAsync(ct);
        }, ct);

        return result.Succeeded ? Result.Ok(reservationId) : Result.Fail<int>(result.Error!);
    }
}