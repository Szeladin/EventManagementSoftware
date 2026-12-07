using UbbEvents.Application.Accounts;
using UbbEvents.Application.Persistence;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Offers;

internal static class ReviewAccess
{
    public static async Task<OfferReviewAccess> LoadAsync(
        IUnitOfWorkFactory units, IRoleAccessProvider roles, Actor actor, CancellationToken ct)
    {
        await using var work = await units.BeginAsync(ct);
        var scopes = await work.Scopes.ListForAsync(actor.UserId, ct);
        return OfferReviewAccess.From(await roles.GetAsync(actor.Roles, ct), actor.HasTwoFactor, scopes);
    }
}