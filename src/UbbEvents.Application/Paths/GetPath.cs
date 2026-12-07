using UbbEvents.Application.Accounts;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Schedule;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Paths;

[RequiresPermission(Permissions.PlanSchedule)]
public sealed class GetPath(IPathQueries queries, IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard)
{
    public async Task<PathEditor?> ExecuteAsync(int pathId, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<GetPath>(ct))!;
        var access = await PlanAccess.LoadAsync(units, roles, actor, ct);

        var editor = await queries.EditorAsync(pathId, ct);
        return editor is not null && access.Covers(editor.MainEventId) ? editor : null;
    }
}