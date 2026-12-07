using UbbEvents.Application.Accounts;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Offers;

[RequiresAnyPermission(Permissions.RecommendOffers, Permissions.DecideOffers)]
public sealed class GetOfferReviewOptions(
    IOfferReviewQueries queries, IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard)
{
    public async Task<OfferReviewOptions> ExecuteAsync(CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<GetOfferReviewOptions>(ct))!;
        var access = await ReviewAccess.LoadAsync(units, roles, actor, ct);
        var options = await queries.OptionsAsync(ct);
        return options with
        {
            CanRecommend = access.RecommendsEverywhere || access.RecommendsInScope,
            CanDecide = access.DecidesEverywhere || access.DecidesInScope,
        };
    }
}