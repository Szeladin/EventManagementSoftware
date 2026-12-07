using UbbEvents.Application.Accounts;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Dictionaries;

namespace UbbEvents.Application.Dictionaries;

[RequiresPermission(Permissions.ManageDictionaries)]
public sealed class GetDictionaryUsage(IOfferReviewQueries queries, IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard)
{
    public async Task<OfferUsage?> ExecuteAsync(DictionaryKind kind, int id, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<GetDictionaryUsage>(ct))!;
        await using (var work = await units.BeginAsync(ct))
        {
            if (await work.Dictionaries.FindAsync(kind, id, ct) is null)
            {
                return null;
            }
        }

        var access = await ReviewAccess.LoadAsync(units, roles, actor, ct);
        return await queries.UsageAsync(access, actor.UserId, new UsageTarget(kind, id), ct);
    }
}
