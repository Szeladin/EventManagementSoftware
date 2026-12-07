using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Offers;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Accounts;

public sealed class AccountDirectory(IDbContextFactory<AppDbContext> factory) : IAccountDirectory
{
    public async Task<AccountPage> ListAsync(AccountQuery query, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var people =
            from user in db.Users.AsNoTracking()
            join account in db.Accounts.AsNoTracking() on user.Id equals account.Id
            select new { User = user, Account = account };

        foreach (var term in query.Search?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [])
        {
            people = people.Where(p => p.User.Email!.Contains(term) || p.Account.FirstName.Contains(term) || p.Account.LastName.Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(query.Role))
        {
            var role = NormalizeName(query.Role);
            people = people.Where(p => db.UserRoles.Any(ur =>
                ur.UserId == p.User.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.NormalizedName == role)));
        }

        var total = await people.CountAsync(ct);
        var page = await people
            .OrderBy(p => p.Account.LastName).ThenBy(p => p.Account.FirstName).ThenBy(p => p.User.Email)
            .Skip(query.Skip)
            .Take(query.Take)
            .ToListAsync(ct);

        var roles = await RoleNamesAsync(db, [.. page.Select(p => p.User.Id)], ct);
        return new AccountPage([.. page.Select(p => ToItem(p.User, p.Account, roles[p.User.Id]))], total);
    }

    public async Task<AccountListItem?> GetAsync(string userId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        var account = await db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == userId, ct);
        return user is null || account is null ? null : ToItem(user, account, (await RoleNamesAsync(db, [userId], ct))[userId]);
    }

    public async Task<PersonalData?> PersonalDataAsync(string userId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        var account = await db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == userId, ct);
        if (user is null || account is null)
        {
            return null;
        }

        var onSlots = await (
            from r in db.Reservations.AsNoTracking()
            where r.UserId == userId
            join s in db.Slots on r.SlotId equals s.Id
            join o in db.Offers on s.OfferId equals o.Id
            select new { Reservation = r, o.Title, s.Date, Start = (TimeOnly?)s.StartTime })
            .ToListAsync(ct);
        var onPaths = await (
            from r in db.Reservations.AsNoTracking()
            where r.UserId == userId
            join p in db.Paths on r.PathId equals p.Id
            select new { Reservation = r, Title = p.NamePl, p.Date, Start = p.MeetingTime })
            .ToListAsync(ct);
        var waiting = await (
            from w in db.WaitlistEntries.AsNoTracking()
            where w.UserId == userId
            join s in db.Slots on w.SlotId equals s.Id
            join o in db.Offers on s.OfferId equals o.Id
            select new { Entry = w, o.Title, s.Date, s.StartTime })
            .ToListAsync(ct);
        var consents = await (
            from c in db.Consents.AsNoTracking()
            where c.UserId == userId
            join v in db.PrivacyClauseVersions on c.ClauseVersionId equals v.Id
            select new { Consent = c, v.VersionNo })
            .ToListAsync(ct);
        var leading = user.Email is null ? [] : await (
            from l in db.Set<OfferLeader>().AsNoTracking()
            where l.Email == user.Email
            join o in db.Offers on l.OfferId equals o.Id
            orderby o.Id
            select new PersonalLeaderEntry(o.Id, o.Title, l.FirstName, l.LastName, l.Email))
            .ToListAsync(ct);

        return new PersonalData(
            PersonalDataFields.From(user, account),
            [.. onSlots.Concat(onPaths).OrderBy(x => x.Reservation.CreatedAt).Select(x => new PersonalReservation(
                x.Reservation.Id, x.Title, x.Date, x.Start, x.Reservation.Kind.ToString(), x.Reservation.Status.ToString(),
                x.Reservation.ParticipantsCount, x.Reservation.GuardiansCount, x.Reservation.InstitutionName,
                x.Reservation.InstitutionAddress, x.Reservation.GroupDescription, x.Reservation.NeedsBusParking,
                x.Reservation.CreatedAt, x.Reservation.CancelledAt))],
            [.. waiting.OrderBy(x => x.Entry.CreatedAt).Select(x => new PersonalWaitlistEntry(
                x.Entry.Id, x.Title, x.Date, x.StartTime, x.Entry.Kind.ToString(), x.Entry.Status.ToString(),
                x.Entry.ParticipantsCount, x.Entry.GuardiansCount, x.Entry.InstitutionName, x.Entry.InstitutionAddress,
                x.Entry.GroupDescription, x.Entry.CreatedAt))],
            [.. consents.OrderBy(x => x.Consent.GivenAt).Select(x => new PersonalConsent(
                x.VersionNo, x.Consent.Context.ToString(), x.Consent.ReservationId, x.Consent.GivenAt))],
            leading);
    }

    public async Task<IReadOnlyList<RoleItem>> ListRolesAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var roles = await db.Roles.AsNoTracking().ToListAsync(ct);
        var permissions = (await db.RolePermissions.AsNoTracking().ToListAsync(ct)).ToLookup(p => p.RoleId, p => p.Permission);
        var counts = await db.UserRoles
            .GroupBy(ur => ur.RoleId)
            .Select(g => new { RoleId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.RoleId, x => x.Count, ct);

        return [.. roles
            .Select(r => ToItem(r, permissions[r.Id], counts.GetValueOrDefault(r.Id)))
            .OrderBy(r => r.IsBuiltIn ? Array.FindIndex(BuiltInRoles.All, name => BuiltInRoles.Is(name, r.Name)) : int.MaxValue)
            .ThenBy(r => r.Name)];
    }

    public async Task<RoleItem?> GetRoleAsync(string roleId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var role = await db.Roles.AsNoTracking().FirstOrDefaultAsync(r => r.Id == roleId, ct);
        if (role is null)
        {
            return null;
        }

        var permissions = await db.RolePermissions.AsNoTracking().Where(p => p.RoleId == roleId).Select(p => p.Permission).ToListAsync(ct);
        return ToItem(role, permissions, await db.UserRoles.CountAsync(ur => ur.RoleId == roleId, ct));
    }

    public async Task<bool> AnotherActiveAdminExistsAsync(string exceptUserId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var adminRole = NormalizeName(BuiltInRoles.Admin);
        return await db.UserRoles.AnyAsync(
            ur => ur.UserId != exceptUserId
                && db.Roles.Any(r => r.Id == ur.RoleId && r.NormalizedName == adminRole)
                && db.Accounts.Any(a => a.Id == ur.UserId && !a.IsBlocked),
            ct);
    }

    public async Task<IAsyncDisposable> LockAdminChangesAsync(CancellationToken ct = default)
    {
        var db = await factory.CreateDbContextAsync(ct);
        try
        {
            await db.Database.OpenConnectionAsync(ct);
            await db.Database.ExecuteSqlRawAsync(
                """
                DECLARE @result int;
                EXEC @result = sp_getapplock @Resource = N'UbbEvents.Admins', @LockMode = N'Exclusive', @LockOwner = N'Session', @LockTimeout = 15000;
                IF @result < 0 THROW 51000, N'Nie udało się uzyskać blokady zmian administratorów.', 1;
                """, ct);
            return new AdminLock(db);
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }

    public async Task<bool> RoleNameTakenAsync(string name, string? exceptRoleId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var normalized = NormalizeName(name);
        return await db.Roles.AnyAsync(r => r.NormalizedName == normalized && r.Id != exceptRoleId, ct);
    }

    public async Task<IReadOnlyList<string>> RoleHoldersAsync(string roleId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.UserRoles.Where(ur => ur.RoleId == roleId).Select(ur => ur.UserId).ToListAsync(ct);
    }

    public async Task<Result> SetRolesAsync(string userId, IReadOnlyCollection<string> roleNames, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var normalized = roleNames.Select(NormalizeName).ToList();
        var wanted = await db.Roles.Where(r => normalized.Contains(r.NormalizedName!)).Select(r => r.Id).ToListAsync(ct);
        var assigned = await db.UserRoles.Where(ur => ur.UserId == userId).ToListAsync(ct);

        db.UserRoles.RemoveRange(assigned.Where(ur => !wanted.Contains(ur.RoleId)));
        db.UserRoles.AddRange(wanted
            .Where(roleId => assigned.All(ur => ur.RoleId != roleId))
            .Select(roleId => new IdentityUserRole<string> { UserId = userId, RoleId = roleId }));

        return await db.TrySaveAsync(ct);
    }

    public async Task<Result<string>> SaveRoleAsync(
        string? roleId, RoleDefinition role, string? version, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var stored = roleId is null ? null : await db.Roles.FirstOrDefaultAsync(r => r.Id == roleId, ct);
        if (roleId is not null && stored is null)
        {
            return Result.Fail<string>(AppErrors.NotFound);
        }

        if (stored is null)
        {
            stored = new ApplicationRole();
            db.Roles.Add(stored);
        }
        else
        {
            db.Entry(stored).Property(r => r.ConcurrencyStamp).OriginalValue = version;
        }

        stored.Name = role.Name;
        stored.NormalizedName = NormalizeName(role.Name);
        stored.Description = role.Description;
        stored.RequiresTwoFactor = role.RequiresTwoFactor;
        stored.IsScoped = role.IsScoped;
        stored.ConcurrencyStamp = Guid.NewGuid().ToString();

        var permissions = roleId is null ? [] : await db.RolePermissions.Where(p => p.RoleId == roleId).ToListAsync(ct);
        db.RolePermissions.RemoveRange(permissions.Where(p => !role.Permissions.Contains(p.Permission)));
        db.RolePermissions.AddRange(role.Permissions
            .Where(key => permissions.All(p => p.Permission != key))
            .Select(key => new RolePermission { RoleId = stored.Id, Permission = key }));

        var result = await db.TrySaveAsync(ct);
        return result.Succeeded ? Result.Ok(stored.Id) : Result.Fail<string>(result.Error!);
    }

    public async Task<Result> DeleteRoleAsync(string roleId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var role = await db.Roles.FirstOrDefaultAsync(r => r.Id == roleId, ct);
        if (role is null)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        db.Roles.Remove(role);
        return await db.TrySaveAsync(ct);
    }

    private static string NormalizeName(string name) => name.Normalize().ToUpperInvariant();

    private sealed class AdminLock(AppDbContext db) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                await db.Database.ExecuteSqlRawAsync("EXEC sp_releaseapplock @Resource = N'UbbEvents.Admins', @LockOwner = N'Session';");
            }
            finally
            {
                await db.DisposeAsync();
            }
        }
    }

    private static async Task<ILookup<string, string>> RoleNamesAsync(AppDbContext db, List<string> userIds, CancellationToken ct) =>
        (await (
            from userRole in db.UserRoles
            join role in db.Roles on userRole.RoleId equals role.Id
            where userIds.Contains(userRole.UserId)
            select new { userRole.UserId, Name = role.Name! })
            .ToListAsync(ct))
        .OrderBy(x => x.Name)
        .ToLookup(x => x.UserId, x => x.Name);

    private static AccountListItem ToItem(ApplicationUser user, Account account, IEnumerable<string> roles) =>
        new(user.Id, account.FirstName, account.LastName, user.Email!, user.EmailConfirmed, account.IsBlocked, user.TwoFactorEnabled, [.. roles]);

    private static RoleItem ToItem(ApplicationRole role, IEnumerable<string> permissions, int userCount)
    {
        var effective = RoleAccess.Create(role.Name!, role.RequiresTwoFactor, role.IsScoped, permissions);
        return new RoleItem(
            role.Id,
            role.Name!,
            role.Description,
            BuiltInRoles.IsBuiltIn(role.Name!),
            BuiltInRoles.IsLocked(role.Name!),
            effective.RequiresTwoFactor,
            effective.IsScoped,
            [.. Permissions.All.Select(p => p.Key).Where(effective.Permissions.Contains)],
            userCount,
            role.ConcurrencyStamp);
    }
}