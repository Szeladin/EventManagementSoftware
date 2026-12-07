using UbbEvents.Application.Security;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Accounts;

public enum SecondFactor
{
    Authenticator,
    RecoveryCode,
}

[Anonymous]
public sealed class SignInWithSecondFactor(
    ISessionSignIn session, SignInJournal journal, IAccountIdentity identity, AccountEmails emails, IAccountLinks links)
{
    public async Task<LoginResult> ExecuteAsync(SecondFactor factor, string code, bool remember, CancellationToken ct = default)
    {
        if (await session.PendingTwoFactorUserAsync(ct) is not { } pending)
        {
            return LoginResult.NoPendingLogin;
        }

        var wasLockedOut = await identity.IsLockedOutAsync(pending, ct);
        var digits = code.Replace(" ", string.Empty, StringComparison.Ordinal);
        var outcome = factor == SecondFactor.RecoveryCode
            ? await session.SignInWithRecoveryCodeAsync(digits, ct)
            : await session.SignInWithAuthenticatorAsync(digits.Replace("-", string.Empty, StringComparison.Ordinal), remember, ct);

        if (outcome.UserId is not { } userId)
        {
            return LoginResult.NoPendingLogin;
        }

        if (outcome.Status == SignInStatus.Succeeded)
        {
            await journal.SucceededAsync(userId, factor.ToString(), ct);
            return LoginResult.SignedIn;
        }

        await journal.FailedAsync(userId, factor.ToString(), outcome.Status, ct);
        if (!wasLockedOut && await identity.IsLockedOutAsync(userId, ct))
        {
            await AskOwnerAsync(userId, ct);
            return LoginResult.LockedOut;
        }

        return outcome.Status == SignInStatus.LockedOut ? LoginResult.LockedOut : LoginResult.Failed;
    }

    private async Task AskOwnerAsync(string userId, CancellationToken ct)
    {
        if (await identity.FindAsync(userId, ct) is { } account)
        {
            await emails.SendAsync(account, EmailKinds.TwoFactorFailed, links.ForgotPassword(), ct);
        }
    }
}
