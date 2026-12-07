namespace UbbEvents.Application.Configuration;

public interface IAppSettingsQueries
{
    Task<AppSettingsItem> GetAsync(CancellationToken ct = default);
}