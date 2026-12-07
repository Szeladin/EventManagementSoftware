using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Offers;

[RequiresPermission(Permissions.RecommendOffers)]
public sealed class RecommendOffer(IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard, TimeProvider time)
{
    public async Task<Result> ExecuteAsync(RecommendationInput input, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<RecommendOffer>(ct))!;
        var access = await ReviewAccess.LoadAsync(units, roles, actor, ct);

        await using var work = await units.BeginAsync(ct);
        if (await ReviewTarget.FindAsync(work, access, input.OfferId, ct) is not { } target)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        var (offer, edition) = target;
        if (offer.UnitId is not null && !access.CanRecommend(edition.Id, offer.UnitId))
        {
            return Result.Fail(AppErrors.OutsideScope);
        }

        if (!work.Offers.TrySetVersion(offer, input.RowVersion))
        {
            return Result.Fail(AppErrors.Concurrency);
        }

        return await work.ApplyAsync(() => offer.Recommend(input.Positive, input.Note, actor.UserId, time.GetUtcNow(), access.ReviewsOwn), ct);
    }
}