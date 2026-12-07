using UbbEvents.Application.Accounts;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Reservations;

[RequiresPermission(Permissions.ManageReservations)]
public sealed class GetReservationTerm(IReservationQueries queries, IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard)
{
    public async Task<PanelTerm?> ExecuteAsync(int slotId, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<GetReservationTerm>(ct))!;
        await using var work = await units.BeginAsync(ct);
        var access = await PanelAccess.LoadAsync(work, roles, actor, ct);

        var term = await queries.TermAsync(slotId, ct);
        return term is not null && access.Covers(term.MainEventId) ? term : null;
    }
}