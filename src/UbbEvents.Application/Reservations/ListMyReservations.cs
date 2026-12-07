using UbbEvents.Application.Common;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Reservations;

[SignedIn]
public sealed class ListMyReservations(IReservationQueries queries, AccessGuard guard, TimeProvider time)
{
    public async Task<IReadOnlyList<MyReservation>> ExecuteAsync(CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<ListMyReservations>(ct);
        var localNow = time.LocalNow();
        var today = DateOnly.FromDateTime(localNow);

        return [.. (await queries.MineAsync(userId, ct))
            .Select(row => new MyReservation(
                row,
                row.Status == ReservationStatus.Confirmed && !row.SlotCancelled
                    && ReservationRules.CanChange(row.Date, row.StartTime, row.ChangeDeadlineDays, localNow),
                ReservationRules.LastChangeDay(row.Date, row.ChangeDeadlineDays)))
            .OrderBy(r => r.IsUpcoming(today) ? 0 : 1)
            .ThenBy(r => r.IsUpcoming(today) ? r.Row.Date.DayNumber : -r.Row.Date.DayNumber)
            .ThenBy(r => r.Row.StartTime)
            .ThenBy(r => r.Row.Id)];
    }
}