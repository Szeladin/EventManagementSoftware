using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Dictionaries;

namespace UbbEvents.Application.Dictionaries;

[RequiresPermission(Permissions.ManageDictionaries)]
public sealed class DeleteDictionaryEntry(IUnitOfWorkFactory units, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(DictionaryKind kind, int id, CancellationToken ct = default)
    {
        await guard.EnsureAsync<DeleteDictionaryEntry>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Dictionaries.FindAsync(kind, id, ct) is not { } entry)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        work.Dictionaries.Remove(entry);
        return await work.SaveAsync(ct);
    }
}
