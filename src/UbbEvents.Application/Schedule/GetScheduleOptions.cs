using UbbEvents.Application.Accounts;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Schedule;

[RequiresPermission(Permissions.PlanSchedule)]
public sealed class GetScheduleOptions(
    IScheduleQueries queries, IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard)
{
    public async Task<IReadOnlyList<ScheduleEventOption>> ExecuteAsync(CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<GetScheduleOptions>(ct))!;
        var access = await PlanAccess.LoadAsync(units, roles, actor, ct);
        return await queries.MainEventsAsync(access, ct);
    }
}