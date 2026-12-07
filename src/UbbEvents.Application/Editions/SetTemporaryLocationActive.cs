using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Editions;

[RequiresPermission(Permissions.ManageEditions)]
public sealed class SetTemporaryLocationActive(IUnitOfWorkFactory units, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(int editionId, int id, bool active, CancellationToken ct = default)
    {
        await guard.EnsureAsync<SetTemporaryLocationActive>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Locations.FindTemporaryAsync(editionId, id, ct) is not { } location)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        location.SetActive(active);
        return await work.SaveAsync(ct);
    }
}