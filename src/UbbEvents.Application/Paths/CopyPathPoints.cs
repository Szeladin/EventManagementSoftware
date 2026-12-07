using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Schedule;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Paths;

[RequiresPermission(Permissions.PlanSchedule)]
public sealed class CopyPathPoints(IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard)
{
    public async Task<Result<int>> ExecuteAsync(int pathId, int sourcePathId, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<CopyPathPoints>(ct))!;
        var access = await PlanAccess.LoadAsync(units, roles, actor, ct);

        await using var work = await units.BeginAsync(ct);
        if (await PathTarget.FindAsync(work, access, pathId, ct) is not { } path
            || await PathTarget.FindAsync(work, access, sourcePathId, ct) is not { } source)
        {
            return Result.Fail<int>(AppErrors.NotFound);
        }

        var copied = Result.Try(() => path.CopyPoints(source));
        if (!copied.Succeeded)
        {
            return Result.Fail<int>(copied.Error!);
        }

        var saved = await work.SaveAsync(ct);
        return saved.Succeeded ? Result.Ok(copied.Value) : Result.Fail<int>(saved.Error!);
    }
}