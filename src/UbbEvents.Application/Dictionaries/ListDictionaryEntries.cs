using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Dictionaries;

namespace UbbEvents.Application.Dictionaries;

[RequiresPermission(Permissions.ManageDictionaries)]
public sealed class ListDictionaryEntries(IDictionaryQueries queries, AccessGuard guard)
{
    public async Task<IReadOnlyList<DictionaryItem>> ExecuteAsync(DictionaryKind kind, CancellationToken ct = default)
    {
        await guard.EnsureAsync<ListDictionaryEntries>(ct);
        return await queries.ListAsync(kind, ct);
    }
}
