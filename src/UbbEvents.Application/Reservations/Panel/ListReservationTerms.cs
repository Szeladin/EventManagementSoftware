using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Schedule;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Reservations;

[RequiresPermission(Permissions.ManageReservations)]
public sealed class ListReservationTerms(
    IReservationQueries queries, IScheduleQueries schedule, IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard, TimeProvider time)
{
    public async Task<ReservationPanel> ExecuteAsync(int? mainEventId, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<ListReservationTerms>(ct))!;
        await using var work = await units.BeginAsync(ct);
        var access = await PanelAccess.LoadAsync(work, roles, actor, ct);
        var events = await schedule.MainEventsAsync(access, ct);

        var chosen = CurrentEvent.Pick(events, mainEventId, time.Today());
        return chosen is null
            ? new ReservationPanel(events, null, [], [])
            : new ReservationPanel(events, chosen.Id, await queries.TermsAsync(chosen.Id, ct), await queries.PathsAsync(chosen.Id, ct));
    }
}