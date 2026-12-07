using UbbEvents.Domain.Configuration;

namespace UbbEvents.Application.Configuration;

public interface IAppSettingsRepository
{
    Task<AppSettings> GetAsync(CancellationToken ct = default);

    bool TrySetVersion(AppSettings settings, string? rowVersion);
}