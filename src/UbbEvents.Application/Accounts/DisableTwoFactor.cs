using UbbEvents.Application.Common;
using UbbEvents.Application.Security;

namespace UbbEvents.Application.Accounts;

[SignedIn]
public sealed class DisableTwoFactor(IAccountIdentity identity, TwoFactorPolicy twoFactor, ISessionSignIn session, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(string password, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<DisableTwoFactor>(ct);

        if (await identity.AuthenticatorStateAsync(userId, ct) is null)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        if (!await identity.CheckPasswordAsync(userId, password, ct))
        {
            return Result.Fail(AppErrors.IncorrectPassword);
        }

        if (await twoFactor.RequiredForAsync(userId, ct))
        {
            return Result.Fail(AppErrors.TwoFactorRequired);
        }

        await identity.SetTwoFactorEnabledAsync(userId, false, ct);
        await session.RefreshAsync(userId, ct);
        return Result.Success;
    }
}
