using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Schedule;

[RequiresPermission(Permissions.PlanSchedule)]
public sealed class FinishPlanning(
    IUnitOfWorkFactory units, IRoleAccessProvider roles, AuthorTermsEmail authorEmail, AccessGuard guard, TimeProvider time)
{
    public async Task<Result> ExecuteAsync(int offerId, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<FinishPlanning>(ct))!;
        var access = await PlanAccess.LoadAsync(units, roles, actor, ct);

        return await units.SerializableAsync(async work =>
        {
            if (await PlanTarget.FindAsync(work, access, offerId, ct) is not { } target)
            {
                return Result.Fail(AppErrors.NotFound);
            }

            var now = time.GetUtcNow();
            var active = await work.Slots.CountActiveAsync(offerId, ct);
            var finished = Result.Try(() => target.Offer.FinishPlanning(active, actor.UserId, now));
            if (!finished.Succeeded)
            {
                return finished;
            }

            await authorEmail.QueueAsync(work, target.Offer, actor.UserId, first: true, note: null, now, ct);
            return await work.SaveAsync(ct);
        }, ct);
    }
}