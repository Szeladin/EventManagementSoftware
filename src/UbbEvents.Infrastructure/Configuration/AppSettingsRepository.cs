using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Configuration;
using UbbEvents.Domain.Configuration;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Configuration;

public sealed class AppSettingsRepository(AppDbContext db) : IAppSettingsRepository
{
    public Task<AppSettings> GetAsync(CancellationToken ct = default) =>
        db.AppSettings.SingleAsync(s => s.Id == AppSettings.SingletonId, ct);

    public bool TrySetVersion(AppSettings settings, string? rowVersion) => db.TrySetRowVersion(settings, rowVersion);
}