using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Editions;

[RequiresPermission(Permissions.ManageEditions)]
public sealed class SetEditionPublished(IUnitOfWorkFactory units, AccessGuard guard, TimeProvider time)
{
    public async Task<Result> ExecuteAsync(int id, bool published, CancellationToken ct = default)
    {
        await guard.EnsureAsync<SetEditionPublished>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Editions.FindAsync(id, ct) is not { } edition)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        var upcoming = published ? 0 : await work.Editions.UpcomingReservationsAsync(id, time.Today(), ct);
        return await work.ApplyAsync(
            () =>
            {
                if (published)
                {
                    edition.Publish();
                }
                else
                {
                    edition.Unpublish(upcoming);
                }
            },
            ct);
    }
}