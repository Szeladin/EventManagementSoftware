using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;

namespace UbbEvents.Application.Reservations;

[SignedIn]
public sealed class LeaveWaitlist(IUnitOfWorkFactory units, AccessGuard guard, TimeProvider time)
{
    public async Task<Result> ExecuteAsync(int entryId, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<LeaveWaitlist>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Waitlist.FindAsync(entryId, ct) is not { } entry || entry.UserId != userId)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        var left = Result.Try(() => entry.Leave(time.GetUtcNow()));
        return left.Succeeded ? await work.SaveAsync(ct) : left;
    }
}