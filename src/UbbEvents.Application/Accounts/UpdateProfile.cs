using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Accounts;

public sealed record ProfileInput(string FirstName, string LastName, Language Language);

[SignedIn]
public sealed class UpdateProfile(IUnitOfWorkFactory units, ISessionSignIn session, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(ProfileInput input, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<UpdateProfile>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Accounts.FindAsync(userId, ct) is not { } account)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        var changed = Result.Try(() =>
        {
            account.Rename(input.FirstName, input.LastName);
            account.ChangeLanguage(input.Language);
        });
        if (!changed.Succeeded)
        {
            return changed;
        }

        var result = await work.SaveAsync(ct);
        if (result.Succeeded)
        {
            await session.RefreshAsync(userId, ct);
        }

        return result;
    }
}
