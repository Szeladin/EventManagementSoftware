using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Editions;

[RequiresPermission(Permissions.ManageEditions)]
public sealed class UpdateReservationSettings(IUnitOfWorkFactory units, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(ReservationSettingsInput input, CancellationToken ct = default)
    {
        await guard.EnsureAsync<UpdateReservationSettings>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Editions.FindAsync(input.EditionId, ct) is not { } edition)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        if (!work.Editions.TrySetVersion(edition, input.RowVersion))
        {
            return Result.Fail(AppErrors.Concurrency);
        }

        return await work.ApplyAsync(
            () => edition.UpdateReservationSettings(input.ChangeDeadlineDays, input.ReminderDaysBefore), ct);
    }
}