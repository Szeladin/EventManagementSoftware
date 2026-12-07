using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Schedule;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;

namespace UbbEvents.Application.Paths;

[RequiresPermission(Permissions.PlanSchedule)]
public sealed class RemovePath(IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(int pathId, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<RemovePath>(ct))!;
        var access = await PlanAccess.LoadAsync(units, roles, actor, ct);

        await using var work = await units.BeginAsync(ct);
        if (await PathTarget.FindAsync(work, access, pathId, ct) is not { } path)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        if (await work.Paths.HadReservationsAsync(pathId, ct))
        {
            return Result.Fail(DomainErrors.PathHasReservations);
        }

        return await work.ApplyAsync(() =>
        {
            path.EnsureRemovable();
            work.Paths.Remove(path);
        }, ct);
    }
}