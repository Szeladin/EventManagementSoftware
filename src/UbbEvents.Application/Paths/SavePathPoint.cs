using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Schedule;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Paths;

[RequiresPermission(Permissions.PlanSchedule)]
public sealed class SavePathPoint(IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard)
{
    public async Task<Result<int>> ExecuteAsync(SavePathPointInput input, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<SavePathPoint>(ct))!;
        var access = await PlanAccess.LoadAsync(units, roles, actor, ct);

        await using var work = await units.BeginAsync(ct);
        if (await PathTarget.FindAsync(work, access, input.PathId, ct) is not { } path)
        {
            return Result.Fail<int>(AppErrors.NotFound);
        }

        PathPoint? added = null;
        var changed = Result.Try(() =>
        {
            if (input.PointId is int pointId)
            {
                path.UpdatePoint(pointId, input.Point);
            }
            else
            {
                added = path.AddPoint(input.Point);
            }
        });
        if (!changed.Succeeded)
        {
            return Result.Fail<int>(changed.Error!);
        }

        var saved = await work.SaveAsync(ct);
        return saved.Succeeded ? Result.Ok(added?.Id ?? input.PointId!.Value) : Result.Fail<int>(saved.Error!);
    }
}