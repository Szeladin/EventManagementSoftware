using UbbEvents.Application.Security;

namespace UbbEvents.Application.Accounts;

public sealed record TwoFactorEnabled(bool Verified, IReadOnlyList<string>? RecoveryCodes = null);

[SignedIn]
public sealed class EnableTwoFactor(IAccountIdentity identity, ISessionSignIn session, AccessGuard guard)
{
    public const int RecoveryCodeCount = 10;

    public async Task<TwoFactorEnabled> ExecuteAsync(string code, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<EnableTwoFactor>(ct);

        var digits = code.Replace(" ", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal);
        if (!await identity.VerifyAuthenticatorCodeAsync(userId, digits, ct))
        {
            return new TwoFactorEnabled(Verified: false);
        }

        var wasEnabled = await identity.AuthenticatorStateAsync(userId, ct) is { Enabled: true };
        await identity.SetTwoFactorEnabledAsync(userId, true, ct);
        await session.MarkTwoFactorAsync(userId, ct);

        return wasEnabled
            ? new TwoFactorEnabled(true)
            : new TwoFactorEnabled(true, await identity.CreateRecoveryCodesAsync(userId, RecoveryCodeCount, ct));
    }
}
