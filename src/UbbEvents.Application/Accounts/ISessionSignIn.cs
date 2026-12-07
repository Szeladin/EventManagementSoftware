namespace UbbEvents.Application.Accounts;

public enum SignInStatus
{
    Succeeded,
    RequiresTwoFactor,
    LockedOut,
    NotAllowed,
    Failed,
}

public sealed record SignInOutcome(SignInStatus Status, string? UserId);

public interface ISessionSignIn
{
    Task RefreshAsync(string userId, CancellationToken ct = default);

    Task KeepOnlyThisAsync(string userId, CancellationToken ct = default);

    Task MarkTwoFactorAsync(string userId, CancellationToken ct = default);

    Task<SignInOutcome> SignInWithPasswordAsync(string userId, string password, bool remember, CancellationToken ct = default);

    Task<string?> PendingTwoFactorUserAsync(CancellationToken ct = default);

    Task<SignInOutcome> SignInWithAuthenticatorAsync(string code, bool remember, CancellationToken ct = default);

    Task<SignInOutcome> SignInWithRecoveryCodeAsync(string code, CancellationToken ct = default);

    Task SignOutAsync(CancellationToken ct = default);
}