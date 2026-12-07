using UbbEvents.Application.Audit;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Audit;

namespace UbbEvents.Application.Accounts;

[SignedIn]
public sealed class GetPersonalData(IAccountDirectory directory, IUnitOfWorkFactory units, TimeProvider time, AccessGuard guard)
{
    public async Task<Result<PersonalData>> ExecuteAsync(CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<GetPersonalData>(ct);

        if (await directory.PersonalDataAsync(userId, ct) is not { } data)
        {
            return Result.Fail<PersonalData>(AppErrors.NotFound);
        }

        await using var work = await units.BeginAsync(ct);
        work.AuditLog.Add(AuditEntry.Create(
            time.GetUtcNow(), userId, AuditAction.Export, AuditEntities.Account, userId, AuditChanges.Details(("Kind", "OwnData"))));
        var saved = await work.SaveAsync(ct);
        return saved.Succeeded ? Result.Ok(data) : Result.Fail<PersonalData>(saved.Error!);
    }
}
