using UbbEvents.Application.Common;
using UbbEvents.Application.Security;

namespace UbbEvents.Application.Reservations;

[SignedIn]
public sealed class ListMyCalendar(ListMyReservations mine, AccessGuard guard, TimeProvider time)
{
    public async Task<IReadOnlyList<MyReservation>> ExecuteAsync(int? reservationId = null, CancellationToken ct = default)
    {
        await guard.SignedInAsync<ListMyCalendar>(ct);

        var today = time.Today();
        return [.. (await mine.ExecuteAsync(ct))
            .Where(r => r.InCalendar(today) && (reservationId is null || r.Row.Id == reservationId))];
    }
}