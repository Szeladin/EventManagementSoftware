using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Offers;

[RequiresPermission(Permissions.DecideOffers)]
public sealed class AcceptOffers(IUnitOfWorkFactory units, IRoleAccessProvider roles, OfferDecisions decisions, AccessGuard guard)
{
    public const int MaxItems = 100;

    public async Task<Result<BulkAcceptResult>> ExecuteAsync(IReadOnlyList<BulkAcceptItem> items, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<AcceptOffers>(ct))!;
        if (items.Count > MaxItems)
        {
            return Result.Fail<BulkAcceptResult>(AppErrors.TooManySelected);
        }

        var access = await ReviewAccess.LoadAsync(units, roles, actor, ct);
        var accepted = 0;
        var skipped = new List<BulkAcceptSkip>();
        foreach (var item in items.DistinctBy(i => i.Id))
        {
            await using var work = await units.BeginAsync(ct);
            var decided = await decisions.DecideAsync(
                work, access, actor.UserId, item.Id, OfferDecision.Accept, null, offer => offer.UpdatedAt == item.UpdatedAt, ct);
            if (decided.Succeeded)
            {
                decided = await work.SaveAsync(ct);
            }

            if (decided.Succeeded)
            {
                accepted++;
            }
            else
            {
                skipped.Add(new BulkAcceptSkip(item.Id, decided.Error!));
            }
        }

        return Result.Ok(new BulkAcceptResult(accepted, skipped));
    }
}