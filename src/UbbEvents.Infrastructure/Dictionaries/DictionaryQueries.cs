using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Dictionaries;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Dictionaries;

public sealed class DictionaryQueries(IDbContextFactory<AppDbContext> factory) : IDictionaryQueries
{
    public async Task<IReadOnlyList<DictionaryItem>> ListAsync(DictionaryKind kind, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        if (kind == DictionaryKind.ActivityType)
        {
            return await db.ActivityTypes.AsNoTracking()
                .OrderBy(e => e.SortOrder)
                .ThenBy(e => e.NamePl)
                .Select(e => new DictionaryItem(
                    e.Id, e.NamePl, e.NameEn, e.SortOrder, e.IsActive, new ActivityTypeSections(e.HasSchedule, e.HasParticipantLimit)))
                .ToListAsync(ct);
        }

        return await DictionaryTables.Of(db, kind).AsNoTracking()
            .OrderBy(e => e.SortOrder)
            .ThenBy(e => e.NamePl)
            .Select(e => new DictionaryItem(e.Id, e.NamePl, e.NameEn, e.SortOrder, e.IsActive, null))
            .ToListAsync(ct);
    }
}