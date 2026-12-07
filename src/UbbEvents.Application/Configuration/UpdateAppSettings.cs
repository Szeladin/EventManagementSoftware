using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;

namespace UbbEvents.Application.Configuration;

[RequiresAdmin]
public sealed class UpdateAppSettings(IUnitOfWorkFactory units, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(AppSettingsItem input, CancellationToken ct = default)
    {
        await guard.EnsureAsync<UpdateAppSettings>(ct);

        await using var work = await units.BeginAsync(ct);
        var settings = await work.Settings.GetAsync(ct);
        if (!work.Settings.TrySetVersion(settings, input.RowVersion))
        {
            return Result.Fail(AppErrors.Concurrency);
        }

        return await work.ApplyAsync(
            () => settings.Update(
                input.AnonymizationDaysAfterEdition, input.AuditRetentionMonths, input.InactiveAccountMonths, input.InactiveDeletionDays),
            ct);
    }
}