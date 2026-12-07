using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Offers;

[SignedIn]
public sealed class GetOfferFormOptions(IOfferQueries queries, IAccountIdentity identity, AccessGuard guard, TimeProvider time)
{
    public async Task<OfferFormOptions> ExecuteAsync(int? offerId, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<GetOfferFormOptions>(ct);
        var options = await queries.FormOptionsAsync(offerId, userId, time.Today(), ct);
        var self = await identity.FindAsync(userId, ct);
        return self is null ? options : options with { Self = new OfferLeaderData(null, self.FirstName, self.LastName, self.Email) };
    }
}