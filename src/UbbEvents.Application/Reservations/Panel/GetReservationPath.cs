using UbbEvents.Application.Accounts;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Reservations;

[RequiresPermission(Permissions.ManageReservations)]
public sealed class GetReservationPath(IReservationQueries queries, IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard)
{
    public async Task<PanelPath?> ExecuteAsync(int pathId, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<GetReservationPath>(ct))!;
        await using var work = await units.BeginAsync(ct);
        var access = await PanelAccess.LoadAsync(work, roles, actor, ct);

        var path = await queries.PathAsync(pathId, ct);
        return path is not null && access.Covers(path.MainEventId) ? path : null;
    }
}