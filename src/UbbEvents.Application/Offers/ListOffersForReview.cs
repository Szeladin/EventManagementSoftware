using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Offers;

[RequiresAnyPermission(Permissions.RecommendOffers, Permissions.DecideOffers)]
public sealed class ListOffersForReview(
    IOfferReviewQueries queries, IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard, TimeProvider time)
{
    public const int MaxPageSize = 100;

    public async Task<OfferReviewPage> ExecuteAsync(OfferReviewFilter filter, int skip, int take, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<ListOffersForReview>(ct))!;
        var access = await ReviewAccess.LoadAsync(units, roles, actor, ct);
        return await queries.ListAsync(
            access, actor.UserId, filter, Math.Max(skip, 0), Math.Clamp(take, 1, MaxPageSize), time.Today(), ct);
    }
}