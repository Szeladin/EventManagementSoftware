using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Configuration;
using UbbEvents.Domain.Configuration;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Configuration;

public sealed class AppSettingsQueries(IDbContextFactory<AppDbContext> factory) : IAppSettingsQueries
{
    public async Task<AppSettingsItem> GetAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var settings = await db.AppSettings.SingleAsync(s => s.Id == AppSettings.SingletonId, ct);
        return new AppSettingsItem(
            settings.AnonymizationDaysAfterEdition, settings.AuditRetentionMonths, settings.InactiveAccountMonths,
            settings.InactiveDeletionDays, db.RowVersionOf(settings));
    }
}