using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;

namespace UbbEvents.Application.Schedule;

[InternalOnly]
public sealed class CompleteFinishedOffers(IUnitOfWorkFactory units, TimeProvider time, AccessGuard guard)
{
    public const int BatchSize = 200;

    public async Task<int> ExecuteAsync(CancellationToken ct = default)
    {
        await guard.EnsureAsync<CompleteFinishedOffers>(ct);

        var local = time.LocalNow();
        var day = DateOnly.FromDateTime(local);
        var timeOfDay = TimeOnly.FromDateTime(local);
        var now = time.GetUtcNow();

        var completed = 0;
        var result = await units.SerializableAsync(async work =>
        {
            var offers = await work.Offers.FinishedAsync(day, timeOfDay, BatchSize, ct);
            foreach (var offer in offers)
            {
                offer.MarkCompleted(now);
                (await work.Offers.FindPendingChangeAsync(offer.Id, ct))?.Withdraw(now);
            }

            completed = offers.Count;
            return await work.SaveAsync(ct);
        }, ct);

        return result.Succeeded ? completed : 0;
    }
}