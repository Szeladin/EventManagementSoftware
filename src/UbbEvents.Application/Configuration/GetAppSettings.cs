using UbbEvents.Application.Security;

namespace UbbEvents.Application.Configuration;

[RequiresAdmin]
public sealed class GetAppSettings(IAppSettingsQueries queries, AccessGuard guard)
{
    public async Task<AppSettingsItem> ExecuteAsync(CancellationToken ct = default)
    {
        await guard.EnsureAsync<GetAppSettings>(ct);
        return await queries.GetAsync(ct);
    }
}