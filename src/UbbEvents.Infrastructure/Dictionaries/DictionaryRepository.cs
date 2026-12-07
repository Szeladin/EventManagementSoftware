using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Dictionaries;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Dictionaries;

public sealed class DictionaryRepository(AppDbContext db) : IDictionaryRepository
{
    public Task<DictionaryEntry?> FindAsync(DictionaryKind kind, int id, CancellationToken ct = default) =>
        DictionaryTables.Of(db, kind).FirstOrDefaultAsync(e => e.Id == id, ct);

    public Task<bool> NameTakenAsync(DictionaryKind kind, string namePl, int? exceptId, CancellationToken ct = default) =>
        DictionaryTables.Of(db, kind).AnyAsync(e => e.NamePl == namePl && e.Id != (exceptId ?? 0), ct);

    public void Add(DictionaryEntry entry) => db.Add(entry);

    public void Remove(DictionaryEntry entry) => db.Remove(entry);
}
