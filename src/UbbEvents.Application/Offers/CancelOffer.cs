using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Offers;

[SignedIn]
public sealed class CancelOffer(IUnitOfWorkFactory units, AccessGuard guard, TimeProvider time)
{
    public async Task<Result> ExecuteAsync(int id, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<CancelOffer>(ct);

        return await units.SerializableAsync(async work =>
        {
            if (await work.Offers.FindMineAsync(id, userId, ct) is not { } offer)
            {
                return Result.Fail(AppErrors.NotFound);
            }

            if (offer.Status == OfferStatus.Draft)
            {
                work.Offers.Remove(offer);
                return await work.SaveAsync(ct);
            }

            var slots = await work.Slots.ForOfferAsync(id, ct);
            if (slots.Any(s => s.ReservedPlaces > 0))
            {
                return Result.Fail(AppErrors.OfferHasReservations);
            }

            if (await work.Slots.InPublishedPathAsync([.. slots.Select(s => s.Id)], ct))
            {
                return Result.Fail(AppErrors.OfferInPath);
            }

            var history = await work.Slots.WithHistoryAsync([.. slots.Select(s => s.Id)], ct);
            await work.Slots.RemoveAllAsync([.. slots.Where(s => !history.Contains(s.Id))], ct);
            var now = time.GetUtcNow();
            var pending = await work.Offers.FindPendingChangeAsync(offer.Id, ct);
            return await work.ApplyAsync(
                () =>
                {
                    foreach (var slot in slots.Where(s => history.Contains(s.Id) && !s.IsCancelled))
                    {
                        slot.Cancel(null);
                    }

                    offer.Cancel(userId, now);
                    pending?.Withdraw(now);
                },
                ct);
        }, ct);
    }
}