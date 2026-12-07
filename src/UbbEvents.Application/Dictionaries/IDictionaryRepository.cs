using UbbEvents.Domain.Dictionaries;

namespace UbbEvents.Application.Dictionaries;

public interface IDictionaryRepository
{
    Task<DictionaryEntry?> FindAsync(DictionaryKind kind, int id, CancellationToken ct = default);

    Task<bool> NameTakenAsync(DictionaryKind kind, string namePl, int? exceptId, CancellationToken ct = default);

    void Add(DictionaryEntry entry);

    void Remove(DictionaryEntry entry);
}