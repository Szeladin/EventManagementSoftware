using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Editions;

namespace UbbEvents.Application.Editions;

[RequiresPermission(Permissions.ManageEditions)]
public sealed class SaveMainEvent(IUnitOfWorkFactory units, AccessGuard guard)
{
    public async Task<Result<int>> ExecuteAsync(MainEventInput input, CancellationToken ct = default)
    {
        await guard.EnsureAsync<SaveMainEvent>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Editions.FindAsync(input.EditionId, ct) is not { } edition
            || (input.Id is int id && edition.MainEvents.All(m => m.Id != id)))
        {
            return Result.Fail<int>(AppErrors.NotFound);
        }

        var before = ScheduleDates.Snapshot(edition);
        MainEvent? created = null;
        var changed = Result.Try(() =>
        {
            if (input.Id is int existing)
            {
                edition.UpdateMainEvent(
                    existing, input.NamePl, input.NameEn, input.DescriptionPl, input.DescriptionEn, input.StartDate, input.EndDate);
            }
            else
            {
                created = edition.AddMainEvent(
                    input.NamePl, input.NameEn, input.DescriptionPl, input.DescriptionEn, input.StartDate, input.EndDate);
            }
        });
        if (!changed.Succeeded)
        {
            return Result.Fail<int>(changed.Error!);
        }

        if (await ScheduleDates.MovedOutsideAsync(work.Editions, edition, before, ct))
        {
            return Result.Fail<int>(AppErrors.ScheduleOutsideDates);
        }

        var saved = await work.SaveAsync(ct);
        return saved.Succeeded ? Result.Ok(created?.Id ?? input.Id!.Value) : Result.Fail<int>(saved.Error!);
    }
}