using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Schedule;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Paths;

[RequiresPermission(Permissions.PlanSchedule)]
public sealed class SavePath(IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard)
{
    public async Task<Result<int>> ExecuteAsync(SavePathInput input, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<SavePath>(ct))!;
        var access = await PlanAccess.LoadAsync(units, roles, actor, ct);
        if (!access.Covers(input.MainEventId))
        {
            return Result.Fail<int>(AppErrors.NotFound);
        }

        var pathId = 0;
        var result = await units.SerializableAsync(async work =>
        {
            if (await work.Editions.FindByMainEventAsync(input.MainEventId, ct) is not { } edition)
            {
                return Result.Fail(AppErrors.NotFound);
            }

            var mainEvent = edition.MainEvents.First(m => m.Id == input.MainEventId);
            var terms = await work.Paths.TermsAsync([.. input.SlotIds.Distinct()], ct);
            if (terms.Count != input.SlotIds.Distinct().Count())
            {
                return Result.Fail(DomainErrors.PathSlotsMismatch);
            }

            EducationPath path;
            if (input.PathId is int id)
            {
                if (await PathTarget.FindAsync(work, access, id, ct) is not { } found || found.MainEventId != input.MainEventId)
                {
                    return Result.Fail(AppErrors.NotFound);
                }

                if (input.Version != PathVersion.Of(found))
                {
                    return Result.Fail(AppErrors.Concurrency);
                }

                var reserved = await work.Paths.ReservedKindsAsync(found.Id, ct);
                var updated = Result.Try(() => found.Update(mainEvent, input.Details, terms, reserved));
                if (!updated.Succeeded)
                {
                    return updated;
                }

                work.Paths.Touch(found);
                path = found;
            }
            else
            {
                var created = Result.Try(() => EducationPath.Create(mainEvent, input.Details, terms));
                if (!created.Succeeded)
                {
                    return Result.Fail(created.Error!);
                }

                path = created.Value!;
                work.Paths.Add(path);
            }

            var saved = await work.SaveAsync(ct);
            pathId = path.Id;
            return saved;
        }, ct);

        return result.Succeeded ? Result.Ok(pathId) : Result.Fail<int>(result.Error!);
    }
}