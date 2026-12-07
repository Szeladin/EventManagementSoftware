using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;

namespace UbbEvents.Application.Offers;

[SignedIn]
public sealed class CommentMyOffer(IUnitOfWorkFactory units, ICommentSignals signals, AccessGuard guard, TimeProvider time)
{
    public async Task<Result> ExecuteAsync(int offerId, string? content, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<CommentMyOffer>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Offers.FindMineAsync(offerId, userId, ct) is not { } offer)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        var result = await work.ApplyAsync(() => offer.AddComment(userId, content, time.GetUtcNow()), ct);
        if (result.Succeeded)
        {
            signals.Notify(offerId);
        }

        return result;
    }
}