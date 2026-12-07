using System.Globalization;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Audit;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Audit;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Application.Schedule;

[RequiresPermission(Permissions.PlanSchedule)]
public sealed class GetSchedulePlan(
    IScheduleQueries queries, IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard, TimeProvider time)
{
    public async Task<SchedulePlan?> ExecuteAsync(int offerId, bool recordRead = true, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<GetSchedulePlan>(ct))!;
        var access = await PlanAccess.LoadAsync(units, roles, actor, ct);
        if (await queries.GetAsync(offerId, ct) is not { } plan || !access.Covers(plan.MainEvent.Id))
        {
            return null;
        }

        if (recordRead)
        {
            await using var work = await units.BeginAsync(ct);
            work.AuditLog.Add(AuditEntry.Create(
                time.GetUtcNow(), actor.UserId, AuditAction.ReadPersonalData, AuditEntities.Offer,
                offerId.ToString(CultureInfo.InvariantCulture), AuditChanges.Details(("Kind", "Leaders"))));
            await work.SaveRequiredAsync(ct);
        }

        var today = time.Today();
        return plan with
        {
            Slots = [.. plan.Slots.Select(s => s with { CanRestore = s.IsCancelled && Slot.CanTakePlaceOn(s.Date, today) })],
        };
    }
}