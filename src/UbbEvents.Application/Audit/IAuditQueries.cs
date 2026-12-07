using UbbEvents.Domain.Audit;

namespace UbbEvents.Application.Audit;

public sealed record AuditEntryPage(IReadOnlyList<AuditEntry> Entries, int Total);

public interface IAuditQueries
{
    Task<AuditEntryPage> PageAsync(
        AuditFilter filter, DateTimeOffset? since, DateTimeOffset? until, int skip, int take, CancellationToken ct = default);

    Task<IReadOnlyDictionary<string, string>> AccountNamesAsync(IReadOnlyCollection<string> ids, CancellationToken ct = default);

    Task<IReadOnlyDictionary<string, string>> RoleNamesAsync(IReadOnlyCollection<string> ids, CancellationToken ct = default);
}