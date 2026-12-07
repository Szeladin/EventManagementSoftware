using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Reservations;

[SignedIn]
public sealed class JoinWaitlist(IUnitOfWorkFactory units, AccessGuard guard, TimeProvider time)
{
    public async Task<Result<int>> ExecuteAsync(ReserveSlotInput input, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<JoinWaitlist>(ct);
        if (!input.ClauseAccepted)
        {
            return Result.Fail<int>(AppErrors.ClauseRequired);
        }

        var now = time.GetUtcNow();
        var entryId = 0;
        var result = await units.TransactionAsync(async work =>
        {
            if (await work.Accounts.FindAsync(userId, ct) is not { } account
                || await work.Reservations.FindSlotAsync(input.SlotId, ct) is not { } found
                || await work.Editions.FindByMainEventAsync(found.MainEventId, ct) is not { } edition)
            {
                return Result.Fail(AppErrors.NotFound);
            }

            if (await work.Waitlist.FindWaitingAsync(userId, input.SlotId, ct) is not null)
            {
                return Result.Fail(AppErrors.AlreadyOnWaitlist);
            }

            if (input.Details.Kind == ReservationKind.Private
                && await work.Reservations.HasActivePrivateOnSlotAsync(userId, input.SlotId, ct))
            {
                return Result.Fail(AppErrors.PrivateReservationExists);
            }

            var joined = Result.Try(() => WaitlistEntry.Join(account, found.Slot, edition, input.Details, time.LocalNow(), now));
            if (!joined.Succeeded)
            {
                return Result.Fail(joined.Error!);
            }

            var entry = joined.Value!;
            work.Waitlist.Add(entry);
            var saved = await work.SaveAsync(ct);
            entryId = entry.Id;
            return saved;
        }, ct);

        return result.Succeeded ? Result.Ok(entryId) : Result.Fail<int>(result.Error!);
    }
}