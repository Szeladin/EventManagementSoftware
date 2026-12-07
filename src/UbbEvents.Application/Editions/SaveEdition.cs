using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Editions;

namespace UbbEvents.Application.Editions;

[RequiresPermission(Permissions.ManageEditions)]
public sealed class SaveEdition(IUnitOfWorkFactory units, AccessGuard guard)
{
    public async Task<Result<int>> ExecuteAsync(EditionInput input, CancellationToken ct = default)
    {
        await guard.EnsureAsync<SaveEdition>(ct);

        await using var work = await units.BeginAsync(ct);
        if (input.Id is not int id)
        {
            Edition? created = null;
            var added = await work.ApplyAsync(
                () =>
                {
                    created = Edition.Create(
                        input.NamePl, input.NameEn, input.DescriptionPl, input.DescriptionEn, input.StartDate, input.EndDate);
                    work.Editions.Add(created);
                },
                ct);
            return added.Succeeded ? Result.Ok(created!.Id) : Result.Fail<int>(added.Error!);
        }

        if (await work.Editions.FindAsync(id, ct) is not { } edition)
        {
            return Result.Fail<int>(AppErrors.NotFound);
        }

        if (!work.Editions.TrySetVersion(edition, input.RowVersion))
        {
            return Result.Fail<int>(AppErrors.Concurrency);
        }

        var before = ScheduleDates.Snapshot(edition);
        var changed = Result.Try(() => edition.UpdateDetails(
            input.NamePl, input.NameEn, input.DescriptionPl, input.DescriptionEn, input.StartDate, input.EndDate));
        if (!changed.Succeeded)
        {
            return Result.Fail<int>(changed.Error!);
        }

        if (await ScheduleDates.MovedOutsideAsync(work.Editions, edition, before, ct))
        {
            return Result.Fail<int>(AppErrors.ScheduleOutsideDates);
        }

        var saved = await work.SaveAsync(ct);
        return saved.Succeeded ? Result.Ok(edition.Id) : Result.Fail<int>(saved.Error!);
    }
}