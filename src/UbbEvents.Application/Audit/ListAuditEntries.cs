using UbbEvents.Application.Common;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Audit;

namespace UbbEvents.Application.Audit;

public sealed record AuditFilter(
    string? User = null, AuditAction? Action = null, string? EntityType = null, DateOnly? From = null, DateOnly? To = null);

public sealed record AuditItem(
    long Id,
    DateTimeOffset At,
    string? UserId,
    string? UserName,
    AuditAction Action,
    string EntityType,
    string? EntityId,
    string? EntityLabel,
    IReadOnlyList<AuditChange> Changes);

public sealed record AuditPage(IReadOnlyList<AuditItem> Items, int Total);

[RequiresAdmin]
public sealed class ListAuditEntries(IAuditQueries queries, TimeProvider time, AccessGuard guard)
{
    public const int MaxPageSize = 100;

    private static readonly IReadOnlyDictionary<string, string> Empty = new Dictionary<string, string>();

    public async Task<AuditPage> ExecuteAsync(AuditFilter filter, int skip, int take, CancellationToken ct = default)
    {
        await guard.EnsureAsync<ListAuditEntries>(ct);

        DateTimeOffset? since = filter.From is { } first ? time.StartOfDay(first) : null;
        DateTimeOffset? until = filter.To is { } last ? time.StartOfDay(last.AddDays(1)) : null;
        var page = await queries.PageAsync(filter, since, until, Math.Max(skip, 0), Math.Clamp(take, 1, MaxPageSize), ct);
        var entries = page.Entries;

        var parsed = entries.Select(e => (Entry: e, Changes: e.Changes ?? [])).ToList();
        var accountIds = parsed
            .SelectMany(p => p.Changes.Where(IsAccount).SelectMany(c => new[] { c.Before, c.After }))
            .Concat(entries.Select(e => e.UserId))
            .Concat(entries.Where(e => e.EntityType == AuditEntities.Account).Select(e => e.EntityId))
            .OfType<string>().Distinct().ToList();
        var users = accountIds.Count == 0 ? Empty : await queries.AccountNamesAsync(accountIds, ct);

        var roleIds = parsed
            .SelectMany(p => p.Changes.Where(IsRole).SelectMany(c => new[] { c.Before, c.After }))
            .Concat(entries.Where(e => e.EntityType == AuditEntities.Role).Select(e => e.EntityId))
            .OfType<string>().Distinct().ToList();
        var roles = roleIds.Count == 0 ? Empty : await queries.RoleNamesAsync(roleIds, ct);

        return new AuditPage(
            [.. parsed.Select(p => new AuditItem(
                p.Entry.Id,
                p.Entry.At,
                p.Entry.UserId,
                Name(users, p.Entry.UserId),
                p.Entry.Action,
                p.Entry.EntityType,
                p.Entry.EntityId,
                p.Entry.EntityType switch
                {
                    AuditEntities.Account => Name(users, p.Entry.EntityId),
                    AuditEntities.Role => Name(roles, p.Entry.EntityId),
                    _ => null,
                },
                [.. p.Changes.Select(c => Named(c, users, roles))]))],
            page.Total);
    }

    private static bool IsAccount(AuditChange change) => AuditEntities.AccountFields.Contains(change.Field);

    private static bool IsRole(AuditChange change) => change.Field == AuditEntities.RoleField;

    private static AuditChange Named(
        AuditChange change, IReadOnlyDictionary<string, string> users, IReadOnlyDictionary<string, string> roles)
    {
        var names = IsAccount(change) ? users : IsRole(change) ? roles : null;
        return names is null
            ? change
            : change with { Before = Name(names, change.Before) ?? change.Before, After = Name(names, change.After) ?? change.After };
    }

    private static string? Name(IReadOnlyDictionary<string, string> names, string? id) =>
        id is not null && names.TryGetValue(id, out var name) && name.Length > 0 ? name : null;
}
