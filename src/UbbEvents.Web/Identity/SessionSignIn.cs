using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using UbbEvents.Application.Accounts;
using UbbEvents.Infrastructure.Identity;

namespace UbbEvents.Web.Identity;

public sealed class SessionSignIn(SignInManager<ApplicationUser> signIn, IServiceScopeFactory scopes, IAccessChanges changes)
    : ISessionSignIn
{
    public async Task RefreshAsync(string userId, CancellationToken ct = default)
    {
        var current = await signIn.Context.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        if (!IsSessionOf(current.Principal, userId) || await CurrentUserAsync(userId) is not { } user)
        {
            return;
        }

        var claims = KeptClaims(current.Principal, user.TwoFactorEnabled);
        await signIn.SignInWithClaimsAsync(user, current.Properties ?? new AuthenticationProperties(), claims);
    }

    public async Task KeepOnlyThisAsync(string userId, CancellationToken ct = default)
    {
        await RefreshAsync(userId, ct);
        signIn.Context.Response.OnCompleted(() =>
        {
            changes.NotifyUser(userId, sessionEnded: true);
            return Task.CompletedTask;
        });
    }

    public static Claim[] KeptClaims(ClaimsPrincipal? current, bool twoFactorEnabled) =>
        twoFactorEnabled && current?.HasClaim("amr", "mfa") == true ? [new Claim("amr", "mfa")] : [];

    public static bool IsSessionOf(ClaimsPrincipal? current, string userId) =>
        current?.Identity?.IsAuthenticated == true && current.FindFirstValue(ClaimTypes.NameIdentifier) == userId;

    public async Task MarkTwoFactorAsync(string userId, CancellationToken ct = default)
    {
        var current = await signIn.Context.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        if (!IsSessionOf(current.Principal, userId) || await CurrentUserAsync(userId) is not { } user)
        {
            return;
        }

        await signIn.SignInWithClaimsAsync(user, current.Properties ?? new AuthenticationProperties(), [new Claim("amr", "mfa")]);
    }

    public async Task<SignInOutcome> SignInWithPasswordAsync(string userId, string password, bool remember, CancellationToken ct = default) =>
        await signIn.UserManager.FindByIdAsync(userId) is { } user
            ? Outcome(await signIn.PasswordSignInAsync(user, password, remember, lockoutOnFailure: false), user.Id)
            : new SignInOutcome(SignInStatus.Failed, null);

    public async Task<string?> PendingTwoFactorUserAsync(CancellationToken ct = default) =>
        (await signIn.GetTwoFactorAuthenticationUserAsync())?.Id;

    public async Task<SignInOutcome> SignInWithAuthenticatorAsync(string code, bool remember, CancellationToken ct = default)
    {
        var userId = await PendingTwoFactorUserAsync(ct);
        return Outcome(await signIn.TwoFactorAuthenticatorSignInAsync(code, remember, rememberClient: false), userId);
    }

    public async Task<SignInOutcome> SignInWithRecoveryCodeAsync(string code, CancellationToken ct = default)
    {
        var userId = await PendingTwoFactorUserAsync(ct);
        return Outcome(await signIn.TwoFactorRecoveryCodeSignInAsync(code), userId);
    }

    public Task SignOutAsync(CancellationToken ct = default) => signIn.SignOutAsync();

    private async Task<ApplicationUser?> CurrentUserAsync(string userId)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(userId);
    }

    private static SignInOutcome Outcome(SignInResult result, string? userId) => new(
        result.Succeeded ? SignInStatus.Succeeded
        : result.RequiresTwoFactor ? SignInStatus.RequiresTwoFactor
        : result.IsLockedOut ? SignInStatus.LockedOut
        : result.IsNotAllowed ? SignInStatus.NotAllowed
        : SignInStatus.Failed,
        userId);
}