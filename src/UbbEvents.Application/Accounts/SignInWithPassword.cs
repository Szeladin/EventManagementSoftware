using UbbEvents.Application.Security;

namespace UbbEvents.Application.Accounts;

[Anonymous]
public sealed class SignInWithPassword(
    IAccountIdentity identity,
    IAccountDirectory directory,
    ISessionSignIn session,
    SignInJournal journal,
    TwoFactorPolicy twoFactor,
    IHumanVerification human)
{
    private const string Method = "Password";

    public async Task<LoginResult> ExecuteAsync(string email, string password, bool remember, CancellationToken ct = default)
    {
        if (human.LockedOut(email))
        {
            return LoginResult.LockedOut;
        }

        if (human.Required(email) && !await human.PassedAsync(ct))
        {
            return LoginResult.CaptchaRequired;
        }

        var result = await SignInAsync(email, password, remember, ct);
        switch (result)
        {
            case LoginResult.Failed:
                human.RecordFailure(email);
                return human.LockedOut(email) ? LoginResult.LockedOut : result;
            case LoginResult.SignedIn or LoginResult.RequiresTwoFactor or LoginResult.MustSetUpTwoFactor:
                human.RecordSuccess(email);
                break;
        }

        return result;
    }

    private async Task<LoginResult> SignInAsync(string email, string password, bool remember, CancellationToken ct)
    {
        if (await identity.FindByEmailAsync(email, ct) is not { } found || await directory.GetAsync(found.Id, ct) is not { } account)
        {
            return LoginResult.Failed;
        }

        var outcome = await session.SignInWithPasswordAsync(account.Id, password, remember, ct);
        switch (outcome.Status)
        {
            case SignInStatus.Succeeded:
                await journal.SucceededAsync(account.Id, Method, ct);
                return !account.TwoFactorEnabled && await twoFactor.RequiredForAsync(account.Id, ct)
                    ? LoginResult.MustSetUpTwoFactor
                    : LoginResult.SignedIn;
            case SignInStatus.RequiresTwoFactor:
                return LoginResult.RequiresTwoFactor;
        }

        await journal.FailedAsync(account.Id, Method, outcome.Status, ct);
        if (outcome.Status == SignInStatus.LockedOut
            || (outcome.Status == SignInStatus.NotAllowed && await identity.IsLockedOutAsync(account.Id, ct)))
        {
            return LoginResult.LockedOut;
        }

        if (outcome.Status != SignInStatus.NotAllowed)
        {
            return LoginResult.Failed;
        }

        if (await identity.CheckPasswordAsync(account.Id, password, ct))
        {
            return account.IsBlocked ? LoginResult.Blocked : LoginResult.EmailNotConfirmed;
        }

        return LoginResult.Failed;
    }
}