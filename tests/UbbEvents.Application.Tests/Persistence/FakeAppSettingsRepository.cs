using UbbEvents.Application.Configuration;
using UbbEvents.Domain.Configuration;

namespace UbbEvents.Application.Tests.Persistence;

public sealed class FakeAppSettingsRepository : IAppSettingsRepository
{
    public AppSettings Current { get; } = AppSettings.CreateDefault();

    public Task<AppSettings> GetAsync(CancellationToken ct = default) => Task.FromResult(Current);

    public bool TrySetVersion(AppSettings settings, string? rowVersion) => rowVersion == FakeEditionRepository.CurrentVersion;
}