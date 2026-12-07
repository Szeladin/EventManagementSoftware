using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Editions;
using UbbEvents.Domain.Editions;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Editions;

public sealed class EditionQueries(IDbContextFactory<AppDbContext> factory) : IEditionQueries
{
    public async Task<IReadOnlyList<EditionListItem>> ListAsync(DateOnly today, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var editions = await db.Editions.AsNoTracking()
            .Include(e => e.TimeWindows)
            .OrderByDescending(e => e.StartDate).ThenByDescending(e => e.Id)
            .ToListAsync(ct);

        return [.. editions.Select(e =>
            new EditionListItem(e.Id, e.NamePl, e.NameEn, e.StartDate, e.EndDate, e.StatusOn(today), Windows(e, today)))];
    }

    public async Task<EditionDetails?> GetAsync(int id, DateOnly today, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var edition = await db.Editions
            .Include(e => e.MainEvents)
            .Include(e => e.TimeWindows)
            .FirstOrDefaultAsync(e => e.Id == id, ct);
        if (edition is null)
        {
            return null;
        }

        return new EditionDetails(
            edition.Id,
            edition.NamePl,
            edition.NameEn,
            edition.DescriptionPl,
            edition.DescriptionEn,
            edition.StartDate,
            edition.EndDate,
            edition.StatusOn(today),
            edition.ChangeDeadlineDays,
            edition.ReminderDaysBefore,
            db.RowVersionOf(edition),
            [.. edition.MainEvents.OrderBy(m => m.StartDate).ThenBy(m => m.Id).Select(m =>
                new MainEventItem(m.Id, m.NamePl, m.NameEn, m.DescriptionPl, m.DescriptionEn, m.StartDate, m.EndDate, m.ImageId))],
            Windows(edition, today),
            edition.GetTimeWindowWarnings(),
            edition.ImageId,
            edition.AnonymizedAt);
    }

    private static IReadOnlyList<WindowItem> Windows(Edition edition, DateOnly today) =>
        [.. edition.TimeWindows.OrderBy(w => w.Kind).Select(w => new WindowItem(w.Kind, w.OpensOn, w.ClosesOn, w.StateOn(today)))];
}