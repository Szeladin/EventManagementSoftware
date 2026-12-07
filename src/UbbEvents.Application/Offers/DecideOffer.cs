using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Offers;

[RequiresPermission(Permissions.DecideOffers)]
public sealed class DecideOffer(IUnitOfWorkFactory units, IRoleAccessProvider roles, OfferDecisions decisions, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(DecisionInput input, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<DecideOffer>(ct))!;
        var access = await ReviewAccess.LoadAsync(units, roles, actor, ct);

        await using var work = await units.BeginAsync(ct);
        var decided = await decisions.DecideAsync(
            work, access, actor.UserId, input.OfferId, input.Decision, input.Note,
            offer => work.Offers.TrySetVersion(offer, input.RowVersion), ct);
        return decided.Succeeded ? await work.SaveAsync(ct) : decided;
    }
}