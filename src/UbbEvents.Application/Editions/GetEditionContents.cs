using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Editions;

[RequiresPermission(Permissions.ManageEditions)]
public sealed class GetEditionContents(IUnitOfWorkFactory units, AccessGuard guard)
{
    public async Task<EditionContents> ExecuteAsync(int id, CancellationToken ct = default)
    {
        await guard.EnsureAsync<GetEditionContents>(ct);

        await using var work = await units.BeginAsync(ct);
        return await work.Editions.ContentsAsync(id, ct);
    }
}
