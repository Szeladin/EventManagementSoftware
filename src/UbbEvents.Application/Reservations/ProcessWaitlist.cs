using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Privacy;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Privacy;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Reservations;

[InternalOnly]
public sealed class ProcessWaitlist(IUnitOfWorkFactory units, IPrivacyClauses clauses, ReservationEmails emails, TimeProvider time, AccessGuard guard)
{
    public const int BatchSize = 50;

    public async Task<int> ExecuteAsync(CancellationToken ct = default)
    {
        await guard.EnsureAsync<ProcessWaitlist>(ct);

        await using var read = await units.BeginAsync(ct);
        var slots = await read.Waitlist.SlotsWithWaitingAsync(BatchSize, ct);
        var versions = await clauses.ListVersionsAsync(ct);

        var booked = 0;
        foreach (var slotId in slots)
        {
            await units.TransactionAsync(async work =>
            {
                var processed = await ProcessSlotAsync(work, slotId, versions, ct);
                if (!processed.Succeeded)
                {
                    return Result.Fail(processed.Error!);
                }

                var saved = await work.SaveAsync(ct);
                if (saved.Succeeded)
                {
                    booked += processed.Value;
                }

                return saved;
            }, ct);
        }

        return booked;
    }

    private async Task<Result<int>> ExpireOutsideProgramAsync(IUnitOfWork work, int slotId, CancellationToken ct)
    {
        if (await work.Reservations.FindAnySlotAsync(slotId, ct) is not { } found)
        {
            return Result.Ok(0);
        }

        var now = time.GetUtcNow();
        foreach (var entry in await work.Waitlist.WaitingForSlotAsync(slotId, ct))
        {
            entry.Expire(now);
            await emails.QueueAsync(work, entry.UserId!, EmailKinds.WaitlistExpired, ReservationEmails.Term(found, entry.Places), null, now, ct);
        }

        return Result.Ok(0);
    }

    private async Task<Result<int>> ProcessSlotAsync(
        IUnitOfWork work, int slotId, IReadOnlyList<PrivacyClauseVersion> versions, CancellationToken ct)
    {
        if (await work.Reservations.FindSlotAsync(slotId, ct) is not { } found)
        {
            return await ExpireOutsideProgramAsync(work, slotId, ct);
        }

        if (await work.Editions.FindByMainEventAsync(found.MainEventId, ct) is not { } edition)
        {
            return Result.Ok(0);
        }

        var now = time.GetUtcNow();
        var localNow = time.LocalNow();
        var waiting = (await work.Waitlist.WaitingForSlotAsync(slotId, ct)).ToList();
        if (WaitlistEntry.HasExpired(edition, found.Slot, localNow))
        {
            foreach (var entry in waiting)
            {
                entry.Expire(now);
                await emails.QueueAsync(work, entry.UserId!, EmailKinds.WaitlistExpired, ReservationEmails.Term(found, entry.Places), null, now, ct);
            }

            return Result.Ok(0);
        }

        foreach (var entry in waiting.Where(e => !found.Slot.Allows(e.Kind)).ToList())
        {
            waiting.Remove(entry);
            entry.Expire(now);
            await emails.QueueAsync(work, entry.UserId!, EmailKinds.WaitlistExpired, ReservationEmails.Term(found, entry.Places), null, now, ct);
        }

        if (!ReservationRules.CanReserve(edition, found.Slot.Date, found.Slot.StartTime, localNow))
        {
            return Result.Ok(0);
        }

        var free = found.Slot.FreePlaces;
        var booked = 0;
        while (WaitlistEntry.FirstThatFits(waiting, free) is { } entry)
        {
            waiting.Remove(entry);
            if (await work.Accounts.FindAsync(entry.UserId!, ct) is not { IsBlocked: false } account)
            {
                entry.Expire(now);
                continue;
            }

            if (!await work.Reservations.TryTakeSlotPlacesAsync(slotId, entry.Places, ct))
            {
                break;
            }

            if (entry.Kind == ReservationKind.Private && await work.Reservations.HasActivePrivateOnSlotAsync(account.Id, slotId, ct))
            {
                await work.Reservations.ReturnSlotPlacesAsync(slotId, entry.Places, ct);
                entry.Expire(now);
                await emails.QueueAsync(work, account.Id, EmailKinds.WaitlistExpired, ReservationEmails.Term(found, entry.Places), null, now, ct);
                continue;
            }

            var booking = Result.Try(() => entry.Book(account, found.Slot, edition, localNow, now));
            if (!booking.Succeeded)
            {
                return Result.Fail<int>(booking.Error!);
            }

            var reservation = booking.Value!;
            work.Reservations.Add(reservation);
            var saved = await work.SaveAsync(ct);
            if (!saved.Succeeded)
            {
                return Result.Fail<int>(saved.Error!);
            }

            entry.LinkReservation(reservation.Id);
            var joinedOn = time.LocalDay(entry.CreatedAt);
            var clause = PrivacyClauseVersion.Current(versions, joinedOn);
            if (clause is not null)
            {
                work.Consents.Add(Consent.ForReservation(entry.UserId!, clause.Id, reservation.Id, entry.CreatedAt));
            }

            await emails.QueueAsync(work, entry.UserId!, EmailKinds.WaitlistBooked, ReservationEmails.Term(found, reservation), null, now, ct);
            free -= entry.Places;
            booked++;
        }

        return Result.Ok(booked);
    }
}