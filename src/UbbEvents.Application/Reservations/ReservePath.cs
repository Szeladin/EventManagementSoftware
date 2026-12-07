using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Privacy;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Privacy;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Reservations;

[SignedIn]
public sealed class ReservePath(
    IUnitOfWorkFactory units, IPrivacyClauses clauses, ReservationEmails emails, AccessGuard guard, TimeProvider time)
{
    public async Task<Result<int>> ExecuteAsync(ReservePathInput input, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<ReservePath>(ct);
        if (!input.ClauseAccepted)
        {
            return Result.Fail<int>(AppErrors.ClauseRequired);
        }

        var clause = PrivacyClauseVersion.Current(await clauses.ListVersionsAsync(ct), time.Today());
        var result = await TryAsync(userId, input, clause, ct);
        if (result.Error == AppErrors.Concurrency)
        {
            result = await TryAsync(userId, input, clause, ct);
        }

        return result;
    }

    private async Task<Result<int>> TryAsync(string userId, ReservePathInput input, PrivacyClauseVersion? clause, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var reservationId = 0;
        var result = await units.TransactionAsync(async work =>
        {
            if (await work.Accounts.FindAsync(userId, ct) is not { } account
                || await work.Reservations.FindPathAsync(input.PathId, ct) is not { Start: TimeOnly start } found
                || await work.Editions.FindByMainEventAsync(found.Path.MainEventId, ct) is not { } edition)
            {
                return Result.Fail(AppErrors.NotFound);
            }

            var booked = Result.Try(() => Reservation.Book(account, found.Path, start, edition, input.Details, time.LocalNow(), now));
            if (!booked.Succeeded)
            {
                return Result.Fail(booked.Error!);
            }

            var reservation = booked.Value!;
            if (!await work.Reservations.TryTakePathPlacesAsync(found.Path.Id, reservation.Places, firstBooking: true, found.CountingSlots, ct))
            {
                return Result.Fail(AppErrors.NoPlaces);
            }

            if (reservation.Kind == ReservationKind.Private
                && await work.Reservations.HasActivePrivateOnPathAsync(userId, found.Path.Id, ct))
            {
                return Result.Fail(AppErrors.PrivateReservationExists);
            }

            work.Reservations.Add(reservation);
            var saved = await work.SaveAsync(ct);
            if (!saved.Succeeded)
            {
                return saved;
            }

            if (clause is not null)
            {
                work.Consents.Add(Consent.ForReservation(userId, clause.Id, reservation.Id, now));
            }

            await emails.QueueAsync(work, userId, EmailKinds.ReservationConfirmed, ReservationEmails.ForPath(found, reservation.Places), null, now, ct);
            reservationId = reservation.Id;
            return await work.SaveAsync(ct);
        }, ct);

        return result.Succeeded ? Result.Ok(reservationId) : Result.Fail<int>(result.Error!);
    }
}