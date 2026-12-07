using UbbEvents.Application.Notifications;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Privacy;

namespace UbbEvents.Application.Accounts;

public sealed record AccountProfile(string Id, string Email, string FirstName, string LastName, Language Language, bool EmailConfirmed);

public sealed record AccountResult(IReadOnlyList<string> Errors)
{
    public static readonly AccountResult Success = new([]);

    public bool Succeeded => Errors.Count == 0;

    public static AccountResult Fail(params string[] errors) => new(errors);
}

public interface IAccountIdentity
{
    Task<AccountProfile?> FindAsync(string userId, CancellationToken ct = default);

    Task<AccountProfile?> FindByEmailAsync(string email, CancellationToken ct = default);

    Task<AccountResult> ChangePasswordAsync(string userId, string currentPassword, string newPassword, CancellationToken ct = default);

    Task<string> CreatePasswordResetTokenAsync(string userId, CancellationToken ct = default);

    Task<bool> IsPasswordResetTokenValidAsync(string userId, string token, CancellationToken ct = default);

    Task<AccountResult> ResetPasswordAsync(string userId, string token, string newPassword, CancellationToken ct = default);

    Task<AccountResult> RegisterAsync(
        Account account, string email, string password, string roleName, Consent? consent,
        Func<string, Task<EmailMessage>> confirmation, CancellationToken ct = default);

    Task DeleteAsync(string userId, CancellationToken ct = default);

    Task<string> CreateEmailConfirmationTokenAsync(string userId, CancellationToken ct = default);

    Task<AccountResult> ConfirmEmailAsync(string userId, string token, CancellationToken ct = default);

    Task<string> CreateEmailChangeTokenAsync(string userId, string newEmail, CancellationToken ct = default);

    Task<AccountResult> ChangeEmailAsync(string userId, string newEmail, string token, CancellationToken ct = default);

    Task<AuthenticatorState?> AuthenticatorStateAsync(string userId, CancellationToken ct = default);

    Task<string?> GetAuthenticatorKeyAsync(string userId, CancellationToken ct = default);

    Task ResetAuthenticatorKeyAsync(string userId, CancellationToken ct = default);

    Task<bool> VerifyAuthenticatorCodeAsync(string userId, string code, CancellationToken ct = default);

    Task SetTwoFactorEnabledAsync(string userId, bool enabled, CancellationToken ct = default);

    Task<IReadOnlyList<string>> CreateRecoveryCodesAsync(string userId, int count, CancellationToken ct = default);

    Task<bool> IsLockedOutAsync(string userId, CancellationToken ct = default);

    Task<bool> CheckPasswordAsync(string userId, string password, CancellationToken ct = default);

    Task RevokeSessionsAsync(string userId, CancellationToken ct = default);
}

public sealed record AuthenticatorState(bool Enabled, bool HasAuthenticator, int RecoveryCodesLeft);
