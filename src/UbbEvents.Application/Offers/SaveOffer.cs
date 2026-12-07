using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;

namespace UbbEvents.Application.Offers;

[SignedIn]
public sealed class SaveOffer(IUnitOfWorkFactory units, AccessGuard guard, TimeProvider time)
{
    public async Task<Result<int>> ExecuteAsync(OfferInput input, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<SaveOffer>(ct);

        await using var work = await units.BeginAsync(ct);
        var applied = await OfferForm.ApplyAsync(work, input, userId, submit: false, time, ct);
        if (!applied.Succeeded)
        {
            return Result.Fail<int>(applied.Error!);
        }

        var saved = await work.SaveAsync(ct);
        return saved.Succeeded ? Result.Ok(applied.Value!.Offer.Id) : Result.Fail<int>(saved.Error!);
    }
}