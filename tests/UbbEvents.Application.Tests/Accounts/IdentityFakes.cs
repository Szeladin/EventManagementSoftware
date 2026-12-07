using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Notifications;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Privacy;

namespace UbbEvents.Application.Tests.Accounts;

public sealed class FakeIdentity : IAccountIdentity
{
    public Dictionary<string, AccountProfile> Accounts { get; } = [];

    public Dictionary<string, string> Passwords { get; } = [];

    public List<string> IssuedTokens { get; } = [];

    public Dictionary<string, int> Stamps { get; } = [];

    private void ChangeStamp(string userId) => Stamps[userId] = Stamps.GetValueOrDefault(userId) + 1;

    public AccountProfile Add(string id, bool emailConfirmed = true, string password = "Haslo1234!")
    {
        var account = new AccountProfile(id, $"{id}@test.local", "Anna", "Nowak", Language.Pl, emailConfirmed);
        Accounts[id] = account;
        Passwords[id] = password;
        return account;
    }

    public Task<AccountProfile?> FindAsync(string userId, CancellationToken ct = default) =>
        Task.FromResult(Accounts.GetValueOrDefault(userId));

    public Task<AccountProfile?> FindByEmailAsync(string email, CancellationToken ct = default) =>
        Task.FromResult(Accounts.Values.FirstOrDefault(a => string.Equals(a.Email, email, StringComparison.OrdinalIgnoreCase)));

    public Task<AccountResult> ChangePasswordAsync(string userId, string currentPassword, string newPassword, CancellationToken ct = default)
    {
        if (Passwords.GetValueOrDefault(userId) != currentPassword)
        {
            return Task.FromResult(AccountResult.Fail("PasswordMismatch"));
        }

        Passwords[userId] = newPassword;
        ChangeStamp(userId);
        return Task.FromResult(AccountResult.Success);
    }

    public Task<string> CreatePasswordResetTokenAsync(string userId, CancellationToken ct = default)
    {
        var token = $"token-{userId}";
        IssuedTokens.Add(token);
        return Task.FromResult(token);
    }

    public Task<bool> IsPasswordResetTokenValidAsync(string userId, string token, CancellationToken ct = default) =>
        Task.FromResult(Accounts.ContainsKey(userId) && token == $"token-{userId}");

    public Task<AccountResult> ResetPasswordAsync(string userId, string token, string newPassword, CancellationToken ct = default)
    {
        if (token != $"token-{userId}")
        {
            return Task.FromResult(AccountResult.Fail("InvalidToken"));
        }

        Passwords[userId] = newPassword;
        ChangeStamp(userId);
        return Task.FromResult(AccountResult.Success);
    }

    public List<string> Deleted { get; } = [];

    public (string UserId, string Role, Consent? Consent)? Registered { get; private set; }

    public AccountResult? NextRegistrationFailure { get; set; }

    public EmailMessage? Confirmation { get; private set; }

    public async Task<AccountResult> RegisterAsync(
        Account account, string email, string password, string roleName, Consent? consent,
        Func<string, Task<EmailMessage>> confirmation, CancellationToken ct = default)
    {
        if (Accounts.Values.Any(a => string.Equals(a.Email, email, StringComparison.OrdinalIgnoreCase)))
        {
            return AccountResult.Fail(AppErrors.EmailTaken);
        }

        if (password.Length < 10)
        {
            return AccountResult.Fail("PasswordTooShort");
        }

        if (NextRegistrationFailure is { } failure)
        {
            return failure;
        }

        Confirmation = await confirmation($"confirm-{account.Id}");

        Accounts[account.Id] = new AccountProfile(account.Id, email, account.FirstName, account.LastName, account.Language, false);
        Passwords[account.Id] = password;
        Registered = (account.Id, roleName, consent);
        return AccountResult.Success;
    }

    public HashSet<string> FailingDeletes { get; } = [];

    public Task DeleteAsync(string userId, CancellationToken ct = default)
    {
        if (FailingDeletes.Contains(userId))
        {
            throw new InvalidOperationException(userId);
        }

        Accounts.Remove(userId);
        Deleted.Add(userId);
        return Task.CompletedTask;
    }

    public Task<string> CreateEmailConfirmationTokenAsync(string userId, CancellationToken ct = default) =>
        Task.FromResult($"confirm-{userId}");

    public Task<AccountResult> ConfirmEmailAsync(string userId, string token, CancellationToken ct = default)
    {
        if (token != $"confirm-{userId}")
        {
            return Task.FromResult(AccountResult.Fail("InvalidToken"));
        }

        Accounts[userId] = Accounts[userId] with { EmailConfirmed = true };
        return Task.FromResult(AccountResult.Success);
    }

    public Task<string> CreateEmailChangeTokenAsync(string userId, string newEmail, CancellationToken ct = default) =>
        Task.FromResult($"change-{userId}-{newEmail}");

    public Task<AccountResult> ChangeEmailAsync(string userId, string newEmail, string token, CancellationToken ct = default)
    {
        if (token != $"change-{userId}-{newEmail}")
        {
            return Task.FromResult(AccountResult.Fail("InvalidToken"));
        }

        Accounts[userId] = Accounts[userId] with { Email = newEmail };
        ChangeStamp(userId);
        return Task.FromResult(AccountResult.Success);
    }

    public const string ValidCode = "123456";

    public Dictionary<string, AuthenticatorState> TwoFactor { get; } = [];

    public Dictionary<string, string> Keys { get; } = [];

    private int issuedKeys;

    private AuthenticatorState StateOf(string userId) => TwoFactor.GetValueOrDefault(userId, new AuthenticatorState(false, false, 0));

    public Task<AuthenticatorState?> AuthenticatorStateAsync(string userId, CancellationToken ct = default) =>
        Task.FromResult(Accounts.ContainsKey(userId) ? StateOf(userId) with { HasAuthenticator = Keys.ContainsKey(userId) } : null);

    public Task<string?> GetAuthenticatorKeyAsync(string userId, CancellationToken ct = default) =>
        Task.FromResult(Keys.GetValueOrDefault(userId));

    public Task ResetAuthenticatorKeyAsync(string userId, CancellationToken ct = default)
    {
        Keys[userId] = $"KEY{++issuedKeys}";
        ChangeStamp(userId);
        return Task.CompletedTask;
    }

    public Task<bool> VerifyAuthenticatorCodeAsync(string userId, string code, CancellationToken ct = default) =>
        Task.FromResult(Accounts.ContainsKey(userId) && code == ValidCode);

    public Task SetTwoFactorEnabledAsync(string userId, bool enabled, CancellationToken ct = default)
    {
        TwoFactor[userId] = StateOf(userId) with { Enabled = enabled };
        ChangeStamp(userId);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> CreateRecoveryCodesAsync(string userId, int count, CancellationToken ct = default)
    {
        TwoFactor[userId] = StateOf(userId) with { RecoveryCodesLeft = count };
        return Task.FromResult<IReadOnlyList<string>>([.. Enumerable.Range(1, count).Select(i => $"code-{i}")]);
    }

    public HashSet<string> LockedOut { get; } = [];

    public List<string> Revoked { get; } = [];

    public Task<bool> IsLockedOutAsync(string userId, CancellationToken ct = default) => Task.FromResult(LockedOut.Contains(userId));

    public Task<bool> CheckPasswordAsync(string userId, string password, CancellationToken ct = default) =>
        Task.FromResult(Passwords.GetValueOrDefault(userId) == password);

    public Task RevokeSessionsAsync(string userId, CancellationToken ct = default)
    {
        Revoked.Add(userId);
        ChangeStamp(userId);
        return Task.CompletedTask;
    }
}

public sealed class FakeSession(FakeIdentity? identity = null) : ISessionSignIn
{
    private readonly Dictionary<string, int> stamps = [];

    public bool IsValidFor(string userId) => stamps.GetValueOrDefault(userId) == identity!.Stamps.GetValueOrDefault(userId);

    private void Reissue(string userId) => stamps[userId] = identity?.Stamps.GetValueOrDefault(userId) ?? 0;

    public SignInStatus NextStatus { get; set; } = SignInStatus.Succeeded;

    public string? Pending { get; set; }

    public bool LockOnAttempt { get; set; }

    public List<string> Refreshed { get; } = [];

    public List<string> TwoFactorMarked { get; } = [];

    public List<(string Kind, string Code)> Attempts { get; } = [];

    public Task<SignInOutcome> SignInWithPasswordAsync(string userId, string password, bool remember, CancellationToken ct = default) =>
        Task.FromResult(new SignInOutcome(NextStatus, userId));

    public Task<string?> PendingTwoFactorUserAsync(CancellationToken ct = default) => Task.FromResult(Pending);

    public Task<SignInOutcome> SignInWithAuthenticatorAsync(string code, bool remember, CancellationToken ct = default)
    {
        Attempts.Add(("Authenticator", code));
        if (LockOnAttempt && Pending is not null)
        {
            identity!.LockedOut.Add(Pending);
        }

        return Task.FromResult(new SignInOutcome(NextStatus, Pending));
    }

    public Task<SignInOutcome> SignInWithRecoveryCodeAsync(string code, CancellationToken ct = default)
    {
        Attempts.Add(("RecoveryCode", code));
        return Task.FromResult(new SignInOutcome(NextStatus, Pending));
    }

    public int SignedOut { get; private set; }

    public Task SignOutAsync(CancellationToken ct = default)
    {
        SignedOut++;
        return Task.CompletedTask;
    }

    public Task RefreshAsync(string userId, CancellationToken ct = default)
    {
        Refreshed.Add(userId);
        Reissue(userId);
        return Task.CompletedTask;
    }

    public List<string> OthersEnded { get; } = [];

    public Task KeepOnlyThisAsync(string userId, CancellationToken ct = default)
    {
        OthersEnded.Add(userId);
        return RefreshAsync(userId, ct);
    }

    public Task MarkTwoFactorAsync(string userId, CancellationToken ct = default)
    {
        TwoFactorMarked.Add(userId);
        Reissue(userId);
        return Task.CompletedTask;
    }
}

public sealed class FakeLinks : IAccountLinks
{
    public string ResetPassword(string userId, string token) => $"https://test/reset?userId={userId}&code={token}";

    public string ForgotPassword() => "https://test/forgot";

    public string ConfirmEmail(string userId, string token, string? returnUrl = null) => $"https://test/confirm?code={token}";

    public string ConfirmEmailChange(string userId, string newEmail, string token) => $"https://test/change?code={token}";

    public string SignIn() => "https://test/login";

    public string Panel() => "https://test/admin";
}

public sealed class FakeComposer : IEmailComposer
{
    public List<EmailRequest> Requests { get; } = [];

    public Task<EmailMessage> ComposeAsync(EmailRequest request, CancellationToken ct = default)
    {
        Requests.Add(request);
        return Task.FromResult(new EmailMessage(request.Recipient.Email, null, request.Kind, request.Url ?? "", request.Url ?? ""));
    }
}

public sealed class FakeHumanVerification : IHumanVerification
{
    public HashSet<string> RequiredFor { get; } = [];

    public List<string> Failures { get; } = [];

    public bool Passed { get; set; }

    public HashSet<string> Locked { get; } = [];

    public List<string> Successes { get; } = [];

    public int? LockAfter { get; set; }

    public bool LockedOut(string email) => Locked.Contains(email);

    public bool Required(string email) => RequiredFor.Contains(email);

    public void RecordSuccess(string email) => Successes.Add(email);

    public void RecordFailure(string email)
    {
        Failures.Add(email);
        if (Failures.Count == LockAfter)
        {
            Locked.Add(email);
        }
    }

    public Task<bool> PassedAsync(CancellationToken ct = default) => Task.FromResult(Passed);
}
