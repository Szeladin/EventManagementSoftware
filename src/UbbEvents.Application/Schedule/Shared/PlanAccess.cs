using UbbEvents.Application.Accounts;
using UbbEvents.Application.Persistence;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Application.Schedule;

internal static class PlanAccess
{
    public static async Task<MainEventAccess> LoadAsync(
        IUnitOfWorkFactory units, IRoleAccessProvider roles, Actor actor, CancellationToken ct)
    {
        await using var work = await units.BeginAsync(ct);
        var scopes = await work.Scopes.ListForAsync(actor.UserId, ct);
        return ScheduleAccess.From(await roles.GetAsync(actor.Roles, ct), actor.HasTwoFactor, scopes);
    }
}