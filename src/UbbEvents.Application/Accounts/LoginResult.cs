namespace UbbEvents.Application.Accounts;

public enum LoginResult
{
    SignedIn,
    MustSetUpTwoFactor,
    RequiresTwoFactor,
    LockedOut,
    Blocked,
    EmailNotConfirmed,
    NoPendingLogin,
    CaptchaRequired,
    Failed,
}