using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Privacy;

namespace UbbEvents.Application.Privacy;

[RequiresAdmin]
public sealed class AddClauseVersion(IUnitOfWorkFactory units, AccessGuard guard, TimeProvider time)
{
    public async Task<Result> ExecuteAsync(ClauseInput input, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<AddClauseVersion>(ct))!;

        await using var work = await units.BeginAsync(ct);
        var last = await work.Clauses.LastNumberAsync(ct);
        if (last != input.LastVersionNo)
        {
            return Result.Fail(AppErrors.Concurrency);
        }

        var saved = await work.ApplyAsync(
            () => work.Clauses.Add(PrivacyClauseVersion.Create(
                last + 1, input.ContentPl, input.ContentEn, input.ValidFrom, time.Today(), actor.UserId, time.GetUtcNow())),
            ct);
        return saved.Error == AppErrors.DuplicateName ? Result.Fail(AppErrors.Concurrency) : saved;
    }
}
