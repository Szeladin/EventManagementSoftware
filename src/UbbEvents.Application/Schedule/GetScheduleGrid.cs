using UbbEvents.Application.Accounts;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Schedule;

[RequiresPermission(Permissions.PlanSchedule)]
public sealed class GetScheduleGrid(
    IScheduleQueries queries, IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard)
{
    public async Task<ScheduleGrid> ExecuteAsync(DateOnly day, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<GetScheduleGrid>(ct))!;
        var access = await PlanAccess.LoadAsync(units, roles, actor, ct);
        var rows = await queries.GridAsync(day, ct);

        return new ScheduleGrid(day, [.. rows
            .GroupBy(r => (r.LocationId, r.LocationName, r.BuildingName, r.RoomCapacity))
            .OrderBy(g => g.Key.BuildingName is null)
            .ThenBy(g => g.Key.BuildingName, StringComparer.CurrentCulture)
            .ThenBy(g => g.Key.LocationName, StringComparer.CurrentCulture)
            .Select(g => new GridRoom(
                g.Key.LocationId, g.Key.LocationName, g.Key.BuildingName, g.Key.RoomCapacity,
                [.. g.Select(r => ToSlot(r, access.Covers(r.MainEventId)))]))]);
    }

    private static GridSlot ToSlot(GridRow row, bool inScope) => inScope
        ? new GridSlot(
            row.SlotId, row.OfferId, row.MainEventId, row.Title, row.StartTime, row.EndTime, row.Capacity,
            row.Capacity is int limit && row.RoomCapacity is int room && limit > room)
        : new GridSlot(row.SlotId, null, row.MainEventId, null, row.StartTime, row.EndTime, null, ExceedsRoom: false);
}