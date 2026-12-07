using UbbEvents.Application.Common;
using UbbEvents.Application.Security;

namespace UbbEvents.Application.Accounts;

[SignedIn]
public sealed class CreateRecoveryCodes(IAccountIdentity identity, AccessGuard guard)
{
    public async Task<Result<IReadOnlyList<string>>> ExecuteAsync(string password, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<CreateRecoveryCodes>(ct);
        if (await identity.AuthenticatorStateAsync(userId, ct) is not { Enabled: true })
        {
            return Result.Fail<IReadOnlyList<string>>(AppErrors.NotFound);
        }

        return await identity.CheckPasswordAsync(userId, password, ct)
            ? Result.Ok(await identity.CreateRecoveryCodesAsync(userId, EnableTwoFactor.RecoveryCodeCount, ct))
            : Result.Fail<IReadOnlyList<string>>(AppErrors.IncorrectPassword);
    }
}
