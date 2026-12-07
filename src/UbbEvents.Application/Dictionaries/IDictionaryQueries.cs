using UbbEvents.Domain.Dictionaries;

namespace UbbEvents.Application.Dictionaries;

public interface IDictionaryQueries
{
    Task<IReadOnlyList<DictionaryItem>> ListAsync(DictionaryKind kind, CancellationToken ct = default);
}