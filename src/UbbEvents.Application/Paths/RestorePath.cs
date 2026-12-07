using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Schedule;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Paths;

[RequiresPermission(Permissions.PlanSchedule)]
public sealed class RestorePath(IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard, TimeProvider time)
{
    public async Task<Result> ExecuteAsync(int pathId, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<RestorePath>(ct))!;
        var access = await PlanAccess.LoadAsync(units, roles, actor, ct);

        await using var work = await units.BeginAsync(ct);
        if (await PathTarget.FindAsync(work, access, pathId, ct) is not { } path)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        var terms = await PathTarget.TermsOfAsync(work, path, ct);
        return await work.ApplyAsync(
            () =>
            {
                path.EnsureFits(terms);
                path.Restore(time.Today(), terms.Count == path.Slots.Count && terms.All(t => !t.IsCancelled));
            },
            ct);
    }
}