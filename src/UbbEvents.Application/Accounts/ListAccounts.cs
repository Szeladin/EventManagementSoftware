using UbbEvents.Application.Security;

namespace UbbEvents.Application.Accounts;

[RequiresAdmin]
public sealed class ListAccounts(IAccountDirectory directory, AccessGuard guard)
{
    public const int MaxPageSize = 100;

    public async Task<AccountPage> ExecuteAsync(AccountQuery query, CancellationToken ct = default)
    {
        await guard.EnsureAsync<ListAccounts>(ct);
        return await directory.ListAsync(query with { Skip = Math.Max(query.Skip, 0), Take = Math.Clamp(query.Take, 1, MaxPageSize) }, ct);
    }
}
