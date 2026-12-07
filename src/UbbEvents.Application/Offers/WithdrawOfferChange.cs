using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;

namespace UbbEvents.Application.Offers;

[SignedIn]
public sealed class WithdrawOfferChange(IUnitOfWorkFactory units, AccessGuard guard, TimeProvider time)
{
    public async Task<Result> ExecuteAsync(int id, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<WithdrawOfferChange>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Offers.FindMineAsync(id, userId, ct) is not { } offer
            || await work.Offers.FindPendingChangeAsync(offer.Id, ct) is not { } pending)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        var now = time.GetUtcNow();
        return await work.ApplyAsync(
            () =>
            {
                pending.Withdraw(now);
                offer.WithdrawChange(userId, now);
            },
            ct);
    }
}