using UbbEvents.Application.Accounts;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Schedule;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Paths;

[RequiresPermission(Permissions.PlanSchedule)]
public sealed class GetPathDayTerms(IPathQueries queries, IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard)
{
    public async Task<IReadOnlyList<PathTermRow>> ExecuteAsync(int mainEventId, DateOnly day, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<GetPathDayTerms>(ct))!;
        var access = await PlanAccess.LoadAsync(units, roles, actor, ct);

        return access.Covers(mainEventId) ? await queries.DayTermsAsync(mainEventId, day, ct) : [];
    }
}