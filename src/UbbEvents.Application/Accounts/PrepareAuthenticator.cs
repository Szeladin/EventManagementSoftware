using UbbEvents.Application.Security;

namespace UbbEvents.Application.Accounts;

public sealed record AuthenticatorSetup(string Key, string Email, bool RequiredForRole, bool AlreadyEnabled = false);

[SignedIn]
public sealed class PrepareAuthenticator(IAccountIdentity identity, ISessionSignIn session, TwoFactorPolicy twoFactor, AccessGuard guard)
{
    public async Task<AuthenticatorSetup?> ExecuteAsync(CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<PrepareAuthenticator>(ct);

        if (await identity.FindAsync(userId, ct) is not { } account || await identity.AuthenticatorStateAsync(userId, ct) is not { } state)
        {
            return null;
        }

        if (state.Enabled)
        {
            return new AuthenticatorSetup(string.Empty, account.Email, RequiredForRole: false, AlreadyEnabled: true);
        }

        var key = await identity.GetAuthenticatorKeyAsync(userId, ct);
        if (string.IsNullOrEmpty(key))
        {
            await identity.ResetAuthenticatorKeyAsync(userId, ct);
            await session.RefreshAsync(userId, ct);
            key = await identity.GetAuthenticatorKeyAsync(userId, ct);
        }

        return new AuthenticatorSetup(key!, account.Email, !state.Enabled && await twoFactor.RequiredForAsync(userId, ct));
    }
}
