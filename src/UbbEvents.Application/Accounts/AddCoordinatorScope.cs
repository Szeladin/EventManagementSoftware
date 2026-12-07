using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Dictionaries;

namespace UbbEvents.Application.Accounts;

[RequiresAdmin]
public sealed class AddCoordinatorScope(IUnitOfWorkFactory units, IAccountDirectory directory, AccessGuard guard)
{
    public async Task<Result<int>> ExecuteAsync(CoordinatorScopeInput input, CancellationToken ct = default)
    {
        await guard.EnsureAsync<AddCoordinatorScope>(ct);

        if (input.MainEventId is null == input.UnitId is null || await directory.GetAsync(input.UserId, ct) is null)
        {
            return Result.Fail<int>(AppErrors.NotFound);
        }

        await using var work = await units.BeginAsync(ct);
        if (await work.Editions.FindAsync(input.EditionId, ct) is not { } edition)
        {
            return Result.Fail<int>(AppErrors.NotFound);
        }

        var targetExists = input.MainEventId is int mainEventId
            ? edition.MainEvents.Any(m => m.Id == mainEventId)
            : await work.Dictionaries.FindAsync(DictionaryKind.Unit, input.UnitId!.Value, ct) is not null;
        if (!targetExists)
        {
            return Result.Fail<int>(AppErrors.NotFound);
        }

        if (await work.Scopes.ExistsAsync(input.UserId, input.EditionId, input.MainEventId, input.UnitId, ct))
        {
            return Result.Fail<int>(AppErrors.ScopeExists);
        }

        var scope = input.MainEventId is int eventId
            ? CoordinatorScope.ForMainEvent(input.UserId, eventId)
            : CoordinatorScope.ForUnit(input.UserId, input.EditionId, input.UnitId!.Value);
        work.Scopes.Add(scope);
        var saved = await work.SaveAsync(ct);
        return saved.Succeeded ? Result.Ok(scope.Id) : Result.Fail<int>(saved.Error!);
    }
}