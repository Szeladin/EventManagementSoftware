using UbbEvents.Application.Common;
using UbbEvents.Application.Security;

namespace UbbEvents.Application.Offers;

[SignedIn]
public sealed class ListMyOffers(IOfferQueries queries, AccessGuard guard, TimeProvider time)
{
    public async Task<MyOffers> ExecuteAsync(CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<ListMyOffers>(ct);
        return new MyOffers(await queries.ListMineAsync(userId, ct), await queries.SubmissionOpenAsync(time.Today(), ct));
    }
}