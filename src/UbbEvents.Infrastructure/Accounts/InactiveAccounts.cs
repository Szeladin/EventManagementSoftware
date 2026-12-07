using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Accounts;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Accounts;

public sealed class InactiveAccounts(IDbContextFactory<AppDbContext> factory) : IInactiveAccounts
{
    public async Task<IReadOnlyList<string>> ToWarnAsync(
        DateTimeOffset inactiveBefore, DateOnly today, int limit, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await Candidates(db, today)
            .Where(a => a.InactivityWarnedAt == null && (a.LastLoginAt ?? a.CreatedAt) < inactiveBefore)
            .OrderBy(a => a.LastLoginAt ?? a.CreatedAt)
            .ThenBy(a => a.Id)
            .Select(a => a.Id)
            .Take(limit)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<string>> ToDeleteAsync(
        DateTimeOffset warnedBefore, DateOnly today, int limit, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await ToDelete(db, warnedBefore, today)
            .OrderBy(a => a.InactivityWarnedAt)
            .ThenBy(a => a.Id)
            .Select(a => a.Id)
            .Take(limit)
            .ToListAsync(ct);
    }

    public async Task<bool> MayDeleteAsync(string userId, DateTimeOffset warnedBefore, DateOnly today, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await ToDelete(db, warnedBefore, today).AnyAsync(a => a.Id == userId, ct);
    }

    private static IQueryable<Account> ToDelete(AppDbContext db, DateTimeOffset warnedBefore, DateOnly today) =>
        Candidates(db, today).Where(a => a.InactivityWarnedAt != null && a.InactivityWarnedAt <= warnedBefore);

    private static IQueryable<Account> Candidates(AppDbContext db, DateOnly today)
    {
        var userRole = BuiltInRoles.User.ToUpperInvariant();
        return
            from account in db.Accounts.AsNoTracking()
            join user in db.Users on account.Id equals user.Id
            where !db.UserRoles.Any(ur => ur.UserId == account.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.NormalizedName != userRole))
                && !db.Offers.Any(o =>
                    (o.AuthorId == account.Id || o.Leaders.Any(l => l.Email == user.Email))
                    && o.Status != OfferStatus.Draft && o.Status != OfferStatus.Rejected && o.Status != OfferStatus.Cancelled
                    && db.Set<MainEvent>().Any(m => m.Id == o.MainEventId && db.Editions.Any(e => e.Id == m.EditionId && e.EndDate >= today)))
                && !db.Reservations.Any(r =>
                    r.UserId == account.Id && r.Status == ReservationStatus.Confirmed
                    && (db.Slots.Any(s => s.Id == r.SlotId && s.Status == SlotStatus.Active && s.Date >= today)
                        || db.Paths.Any(p => p.Id == r.PathId && p.Status == PathStatus.Active && p.Date >= today)))
                && !db.WaitlistEntries.Any(w => w.UserId == account.Id && w.Status == WaitlistStatus.Waiting)
            select account;
    }
}