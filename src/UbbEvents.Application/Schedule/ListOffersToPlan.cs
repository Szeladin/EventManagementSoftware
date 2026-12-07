using UbbEvents.Application.Accounts;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Schedule;

[RequiresPermission(Permissions.PlanSchedule)]
public sealed class ListOffersToPlan(
    IScheduleQueries queries, IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard)
{
    public const int MaxPageSize = 100;

    public async Task<ScheduleOfferPage> ExecuteAsync(ScheduleListFilter filter, int skip, int take, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<ListOffersToPlan>(ct))!;
        var access = await PlanAccess.LoadAsync(units, roles, actor, ct);
        return await queries.ListAsync(access, filter, Math.Max(skip, 0), Math.Clamp(take, 1, MaxPageSize), ct);
    }
}