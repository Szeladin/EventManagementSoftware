using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Editions;

[RequiresPermission(Permissions.ManageEditions)]
public sealed class DeleteMainEvent(IUnitOfWorkFactory units, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(int editionId, int mainEventId, CancellationToken ct = default)
    {
        await guard.EnsureAsync<DeleteMainEvent>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Editions.FindAsync(editionId, ct) is not { } edition)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        var removed = Result.Try(() => edition.RemoveMainEvent(mainEventId));
        if (!removed.Succeeded)
        {
            return Result.Fail(removed.Error!);
        }

        return removed.Value ? await work.SaveAsync(ct) : Result.Fail(AppErrors.NotFound);
    }
}