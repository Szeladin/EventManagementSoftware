using UbbEvents.Application.Common;
using UbbEvents.Application.Security;

namespace UbbEvents.Application.Programme;

[Anonymous]
public sealed class GetProgramActivity(IProgramQueries queries, TimeProvider time)
{
    public async Task<ProgramActivity?> ExecuteAsync(int offerId, CancellationToken ct = default)
    {
        var now = time.LocalNow();
        return await queries.ActivityAsync(offerId, DateOnly.FromDateTime(now), ct) is { } activity
            ? activity with { Terms = [.. activity.Terms.Select(t => t with { Booking = t.BookingOn(activity.Registration, now) })] }
            : null;
    }
}