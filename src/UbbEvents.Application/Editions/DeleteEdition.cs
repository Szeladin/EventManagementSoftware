using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Editions;

[RequiresPermission(Permissions.ManageEditions)]
public sealed class DeleteEdition(IUnitOfWorkFactory units, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(int id, string? confirmedName = null, CancellationToken ct = default)
    {
        await guard.EnsureAsync<DeleteEdition>(ct);

        return await units.SerializableAsync(async work =>
        {
            if (await work.Editions.FindAsync(id, ct) is not { } edition)
            {
                return Result.Fail(AppErrors.NotFound);
            }

            var allowed = Result.Try(() => edition.EnsureCanDelete());
            if (!allowed.Succeeded)
            {
                return allowed;
            }

            var contents = await work.Editions.ContentsAsync(id, ct);
            if (contents.ActiveOffers > 0)
            {
                return Result.Fail(AppErrors.EditionHasActiveOffers);
            }

            if (contents.Reservations > 0)
            {
                return Result.Fail(AppErrors.EditionHadReservations);
            }

            if (contents.HasOffers && !string.Equals(confirmedName?.Trim(), edition.NamePl, StringComparison.Ordinal))
            {
                return Result.Fail(AppErrors.EditionNameMismatch);
            }

            await work.Editions.RemoveAsync(edition, ct);
            return await work.SaveAsync(ct);
        }, ct);
    }
}
