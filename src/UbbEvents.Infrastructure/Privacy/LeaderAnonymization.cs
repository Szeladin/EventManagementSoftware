using Microsoft.EntityFrameworkCore;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Infrastructure.Privacy;

internal static class LeaderAnonymization
{
    public static Task<int> AnonymizeAsync(this IQueryable<OfferLeader> leaders, CancellationToken ct = default) =>
        leaders.ExecuteUpdateAsync(s => s
            .SetProperty(l => l.FirstName, OfferLeader.AnonymizedFirstName)
            .SetProperty(l => l.LastName, OfferLeader.AnonymizedLastName)
            .SetProperty(l => l.Email, OfferLeader.AnonymizedEmail), ct);
}
