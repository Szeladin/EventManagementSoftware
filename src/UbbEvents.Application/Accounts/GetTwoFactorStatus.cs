using UbbEvents.Application.Security;

namespace UbbEvents.Application.Accounts;

public sealed record TwoFactorStatus(bool Enabled, bool HasAuthenticator, int RecoveryCodesLeft, bool RequiredForRole);

[SignedIn]
public sealed class GetTwoFactorStatus(IAccountIdentity identity, TwoFactorPolicy twoFactor, AccessGuard guard)
{
    public async Task<TwoFactorStatus?> ExecuteAsync(CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<GetTwoFactorStatus>(ct);
        return await identity.AuthenticatorStateAsync(userId, ct) is { } state
            ? new TwoFactorStatus(state.Enabled, state.HasAuthenticator, state.RecoveryCodesLeft, await twoFactor.RequiredForAsync(userId, ct))
            : null;
    }
}
