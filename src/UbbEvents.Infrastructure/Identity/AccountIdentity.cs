using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Audit;
using UbbEvents.Application.Common;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Reservations;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Audit;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Privacy;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Notifications;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.Infrastructure.Privacy;
using UbbEvents.Infrastructure.Reservations;
using UbbEvents.Infrastructure.Security;

namespace UbbEvents.Infrastructure.Identity;

public sealed class AccountIdentity(IServiceScopeFactory scopes, IWaitlistSignal waitlist, TimeProvider time)
    : IAccountIdentity
{
    public Task<AccountProfile?> FindAsync(string userId, CancellationToken ct = default) =>
        InScopeAsync((users, db) => ProfileAsync(db, users.FindByIdAsync(userId), ct));

    public Task<AccountProfile?> FindByEmailAsync(string email, CancellationToken ct = default) =>
        InScopeAsync((users, db) => ProfileAsync(db, users.FindByEmailAsync(email), ct));

    public Task<AccountResult> ChangePasswordAsync(
        string userId, string currentPassword, string newPassword, CancellationToken ct = default) =>
        WithUserAsync(userId, (users, user) => users.ChangePasswordAsync(user, currentPassword, newPassword));

    public Task<string> CreatePasswordResetTokenAsync(string userId, CancellationToken ct = default) =>
        InScopeAsync(async (users, _) => await users.GeneratePasswordResetTokenAsync(await RequiredAsync(users, userId)));

    public Task<bool> IsPasswordResetTokenValidAsync(string userId, string token, CancellationToken ct = default) =>
        InScopeAsync(async (users, _) => await users.FindByIdAsync(userId) is { } user
            && await users.VerifyUserTokenAsync(
                user, users.Options.Tokens.PasswordResetTokenProvider, UserManager<ApplicationUser>.ResetPasswordTokenPurpose, token));

    public Task<AccountResult> ResetPasswordAsync(
        string userId, string token, string newPassword, CancellationToken ct = default) =>
        WithUserAsync(userId, (users, user) => users.ResetPasswordAsync(user, token, newPassword));

    public Task<AccountResult> RegisterAsync(
        Account account, string email, string password, string roleName, Consent? consent,
        Func<string, Task<EmailMessage>> confirmation, CancellationToken ct = default) =>
        InScopeAsync(async (users, db) =>
        {
            var user = new ApplicationUser { Id = account.Id, UserName = email, Email = email };

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            db.Accounts.Add(account);
            var created = await users.CreateAsync(user, password);
            if (!created.Succeeded)
            {
                return ToResult(created);
            }

            if (!(await users.AddToRoleAsync(user, roleName)).Succeeded)
            {
                return AccountResult.Fail(AppErrors.RegistrationFailed);
            }

            if (consent is not null)
            {
                db.Consents.Add(consent);
            }

            var message = await confirmation(await users.GenerateEmailConfirmationTokenAsync(user));
            new EmailOutboxRepository(db).Enqueue(message, time.GetUtcNow());
            if (!(await db.TrySaveAsync(ct)).Succeeded)
            {
                return AccountResult.Fail(AppErrors.RegistrationFailed);
            }

            await transaction.CommitAsync(ct);
            return AccountResult.Success;
        });

    public Task DeleteAsync(string userId, CancellationToken ct = default) =>
        InScopeAsync(async (users, db) =>
        {
            if (await users.FindByIdAsync(userId) is not { } user)
            {
                return false;
            }

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await ReleaseReservationsAsync(db, userId, ct);
            await AnonymizeLeadersAsync(db, userId, user.Email, ct);
            await db.OutgoingEmails.Where(e => e.To == user.Email && e.Status != EmailStatus.Sent).ExecuteDeleteAsync(ct);
            if (!(await users.DeleteAsync(user)).Succeeded)
            {
                throw new InvalidOperationException($"Nie udało się usunąć konta {userId}.");
            }

            await transaction.CommitAsync(ct);
            waitlist.PlacesFreed();
            return true;
        });

    public Task<string> CreateEmailConfirmationTokenAsync(string userId, CancellationToken ct = default) =>
        InScopeAsync(async (users, _) => await users.GenerateEmailConfirmationTokenAsync(await RequiredAsync(users, userId)));

    public Task<AccountResult> ConfirmEmailAsync(string userId, string token, CancellationToken ct = default) =>
        WithUserAsync(userId, (users, user) => users.ConfirmEmailAsync(user, token));

    public Task<string> CreateEmailChangeTokenAsync(string userId, string newEmail, CancellationToken ct = default) =>
        InScopeAsync(async (users, _) => await users.GenerateChangeEmailTokenAsync(await RequiredAsync(users, userId), newEmail));

    public Task<AccountResult> ChangeEmailAsync(string userId, string newEmail, string token, CancellationToken ct = default) =>
        InScopeAsync(async (users, db) =>
        {
            if (await users.FindByIdAsync(userId) is not { } user)
            {
                return AccountResult.Fail(AppErrors.NotFound);
            }

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var changed = await users.ChangeEmailAsync(user, newEmail, token);
            if (changed.Succeeded)
            {
                changed = await users.SetUserNameAsync(user, newEmail);
            }

            if (changed.Succeeded)
            {
                await transaction.CommitAsync(ct);
            }

            return ToResult(changed);
        });

    public Task<AuthenticatorState?> AuthenticatorStateAsync(string userId, CancellationToken ct = default) =>
        InScopeAsync(async (users, _) =>
            await users.FindByIdAsync(userId) is { } user
                ? new AuthenticatorState(
                    user.TwoFactorEnabled, await users.GetAuthenticatorKeyAsync(user) is not null, await users.CountRecoveryCodesAsync(user))
                : null);

    public Task<string?> GetAuthenticatorKeyAsync(string userId, CancellationToken ct = default) =>
        InScopeAsync(async (users, _) => await users.GetAuthenticatorKeyAsync(await RequiredAsync(users, userId)));

    public Task ResetAuthenticatorKeyAsync(string userId, CancellationToken ct = default) =>
        InScopeAsync(async (users, _) => await users.ResetAuthenticatorKeyAsync(await RequiredAsync(users, userId)));

    public Task<bool> VerifyAuthenticatorCodeAsync(string userId, string code, CancellationToken ct = default) =>
        InScopeAsync(async (users, _) =>
            await users.FindByIdAsync(userId) is { } user
            && await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, code));

    public Task SetTwoFactorEnabledAsync(string userId, bool enabled, CancellationToken ct = default) =>
        InScopeAsync(async (users, _) =>
        {
            var result = await users.SetTwoFactorEnabledAsync(await RequiredAsync(users, userId), enabled);
            return result.Succeeded ? true : throw new InvalidOperationException($"Nie udało się zmienić 2FA konta {userId}.");
        });

    public Task<IReadOnlyList<string>> CreateRecoveryCodesAsync(string userId, int count, CancellationToken ct = default) =>
        InScopeAsync<IReadOnlyList<string>>(async (users, _) =>
            [.. await users.GenerateNewTwoFactorRecoveryCodesAsync(await RequiredAsync(users, userId), count) ?? []]);

    public Task<bool> IsLockedOutAsync(string userId, CancellationToken ct = default) =>
        InScopeAsync(async (users, _) => await users.IsLockedOutAsync(await RequiredAsync(users, userId)));

    public Task<bool> CheckPasswordAsync(string userId, string password, CancellationToken ct = default) =>
        InScopeAsync(async (users, _) => await users.CheckPasswordAsync(await RequiredAsync(users, userId), password));

    public Task RevokeSessionsAsync(string userId, CancellationToken ct = default) =>
        InScopeAsync(async (users, _) =>
        {
            var result = await users.UpdateSecurityStampAsync(await RequiredAsync(users, userId));
            return result.Succeeded ? true : throw new InvalidOperationException($"Nie udało się unieważnić sesji konta {userId}.");
        });

    private async Task<T> InScopeAsync<T>(Func<UserManager<ApplicationUser>, AppDbContext, Task<T>> operation)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        return await operation(services.GetRequiredService<UserManager<ApplicationUser>>(), services.GetRequiredService<AppDbContext>());
    }

    private static async Task<ApplicationUser> RequiredAsync(UserManager<ApplicationUser> users, string userId) =>
        await users.FindByIdAsync(userId) ?? throw new InvalidOperationException($"Brak konta {userId}.");

    private static readonly string[] Duplicate =
        [nameof(IdentityErrorDescriber.DuplicateEmail), nameof(IdentityErrorDescriber.DuplicateUserName)];

    private static AccountResult ToResult(IdentityResult result) =>
        result.Succeeded
            ? AccountResult.Success
            : new AccountResult([.. result.Errors.Select(e => Duplicate.Contains(e.Code) ? AppErrors.EmailTaken : e.Code).Distinct()]);

    private Task<AccountResult> WithUserAsync(
        string userId, Func<UserManager<ApplicationUser>, ApplicationUser, Task<IdentityResult>> operation) =>
        InScopeAsync(async (users, _) =>
            await users.FindByIdAsync(userId) is { } user
                ? ToResult(await operation(users, user))
                : AccountResult.Fail(AppErrors.NotFound));

    private static async Task<AccountProfile?> ProfileAsync(AppDbContext db, Task<ApplicationUser?> find, CancellationToken ct) =>
        await find is not { } user || await db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == user.Id, ct) is not { } account
            ? null
            : new AccountProfile(user.Id, user.Email ?? "", account.FirstName, account.LastName, account.Language, user.EmailConfirmed);

    private async Task AnonymizeLeadersAsync(AppDbContext db, string userId, string? email, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return;
        }

        var leaders = await db.Set<OfferLeader>()
            .Where(l => l.Email == email)
            .AnonymizeAsync(ct);

        var proposals = 0;
        foreach (var request in await db.OfferChangeRequests.ToListAsync(ct))
        {
            if (request.AnonymizeLeaders(e => string.Equals(e, email, StringComparison.OrdinalIgnoreCase)))
            {
                proposals++;
            }
        }

        if (leaders + proposals > 0)
        {
            db.AuditEntries.Add(AuditEntry.Create(
                time.GetUtcNow(), ActorContext.Current?.UserId, AuditAction.Anonymize, AuditEntities.Account, userId,
                AuditChanges.Details(("Leaders", leaders), ("Proposals", proposals))));
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task ReleaseReservationsAsync(AppDbContext db, string userId, CancellationToken ct)
    {
        var today = time.Today();
        var now = time.GetUtcNow();
        var held = await (
            from reservation in db.Reservations
            where reservation.UserId == userId
            join s in db.Slots on reservation.SlotId equals s.Id into slots
            from slot in slots.DefaultIfEmpty()
            join p in db.Paths on reservation.PathId equals p.Id into paths
            from path in paths.DefaultIfEmpty()
            select new
            {
                Reservation = reservation,
                Upcoming = (slot != null && slot.Status != SlotStatus.Cancelled && slot.Date >= today)
                    || (path != null && path.Status == PathStatus.Active && path.Date >= today),
            })
            .ToListAsync(ct);

        var places = new ReservationRepository(db);
        foreach (var item in held)
        {
            var released = item.Reservation.ReleaseForAccountDeletion(item.Upcoming, now);
            if (released > 0 && item.Reservation.SlotId is int slotId)
            {
                await places.ReturnSlotPlacesAsync(slotId, released, ct);
            }

            if (released > 0 && item.Reservation.PathId is int pathId && await places.FindPathAsync(pathId, ct) is { } found)
            {
                await places.ReturnPathPlacesAsync(pathId, released, found.CountingSlots, ct);
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
