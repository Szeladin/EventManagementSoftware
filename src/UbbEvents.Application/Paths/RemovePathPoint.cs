using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Schedule;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Paths;

[RequiresPermission(Permissions.PlanSchedule)]
public sealed class RemovePathPoint(IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(int pathId, int pointId, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<RemovePathPoint>(ct))!;
        var access = await PlanAccess.LoadAsync(units, roles, actor, ct);

        await using var work = await units.BeginAsync(ct);
        if (await PathTarget.FindAsync(work, access, pathId, ct) is not { } path)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        return await work.ApplyAsync(() => path.RemovePoint(pointId), ct);
    }
}