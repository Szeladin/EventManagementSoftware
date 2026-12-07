using UbbEvents.Application.Security;

namespace UbbEvents.Application.Reservations;

[SignedIn]
public sealed class ListMyWaitlist(IReservationQueries queries, AccessGuard guard)
{
    public async Task<IReadOnlyList<MyWaitlistRow>> ExecuteAsync(CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<ListMyWaitlist>(ct);
        return [.. (await queries.MyWaitlistAsync(userId, ct)).OrderBy(r => r.Date).ThenBy(r => r.StartTime).ThenBy(r => r.Id)];
    }
}