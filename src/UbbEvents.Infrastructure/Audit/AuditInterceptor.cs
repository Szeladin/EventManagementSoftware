using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using UbbEvents.Application.Audit;
using UbbEvents.Domain.Audit;
using UbbEvents.Infrastructure.Security;

namespace UbbEvents.Infrastructure.Audit;

public sealed partial class AuditInterceptor(TimeProvider time, ILogger<AuditInterceptor> logger) : SaveChangesInterceptor
{
    private readonly ConditionalWeakTable<DbContext, List<Added>> added = new();

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Collect(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Collect(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (eventData.Context is { } context && Flush(context))
        {
            try
            {
                context.SaveChanges();
            }
            catch (DbUpdateException ex)
            {
                Abandon(context, ex);
            }
        }

        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context && Flush(context))
        {
            try
            {
                await context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex)
            {
                Abandon(context, ex);
            }
        }

        return result;
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData) => Discard(eventData.Context);

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Discard(eventData.Context);
        return Task.CompletedTask;
    }

    private void Collect(DbContext? context)
    {
        if (context is null || context.Model.FindEntityType(typeof(AuditEntry)) is null)
        {
            return;
        }

        context.ChangeTracker.DetectChanges();
        var now = time.GetUtcNow();
        var userId = ActorContext.Current?.UserId;
        var entries = new List<AuditEntry>();
        List<Added>? created = null;
        foreach (var entry in context.ChangeTracker.Entries().ToList())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)
                || AuditCatalog.Find(entry.Metadata.ClrType) is not { } rule)
            {
                continue;
            }

            switch (entry.State)
            {
                case EntityState.Added:
                    (created ??= []).Add(new Added(entry, rule, userId, now));
                    break;
                case EntityState.Modified when Modified(entry, rule) is { Count: > 0 } changes:
                    entries.Add(AuditEntry.Create(
                        now, userId, rule.Action ?? AuditAction.Update, rule.Entity, Key(entry, rule), changes));
                    break;
                case EntityState.Deleted:
                    entries.Add(AuditEntry.Create(
                        now, userId, rule.Action ?? AuditAction.Delete, rule.Entity, Key(entry, rule),
                        Snapshot(entry, rule, removed: true)));
                    break;
            }
        }

        added.Remove(context);
        if (created is not null)
        {
            added.Add(context, created);
        }

        if (entries.Count > 0)
        {
            context.Set<AuditEntry>().AddRange(entries);
        }
    }

    private bool Flush(DbContext context)
    {
        if (!added.TryGetValue(context, out var created))
        {
            return false;
        }

        added.Remove(context);
        context.Set<AuditEntry>().AddRange(created
            .GroupBy(a => (a.Rule.Entity, Key: Key(a.Entry, a.Rule), Separate: a.Rule.Action is null ? null : a))
            .Select(g => AuditEntry.Create(
                g.First().At, g.First().UserId, g.First().Rule.Action ?? AuditAction.Create, g.Key.Entity, g.Key.Key,
                [.. g.SelectMany(a => Snapshot(a.Entry, a.Rule, removed: false))])));
        return true;
    }

    private void Abandon(DbContext context, Exception ex)
    {
        Discard(context);
        LogLost(logger, ex);
    }

    private void Discard(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        added.Remove(context);
        foreach (var entry in context.ChangeTracker.Entries<AuditEntry>().Where(e => e.State == EntityState.Added).ToList())
        {
            entry.State = EntityState.Detached;
        }
    }

    private static List<AuditChange> Modified(EntityEntry entry, AuditRule rule)
    {
        var changes = new List<AuditChange>();
        foreach (var property in entry.Properties)
        {
            var name = property.Metadata.Name;
            if (property.IsModified && !rule.Ignores(name)
                && AuditChanges.Changed(name, property.OriginalValue, property.CurrentValue, rule.Hides(name)) is { } change)
            {
                changes.Add(change);
            }
        }

        if (changes.Count == 0 || rule.Context is null)
        {
            return changes;
        }

        foreach (var name in rule.Context)
        {
            if (changes.TrueForAll(c => c.Field != name) && AuditChanges.Format(entry.Property(name).CurrentValue) is { } value)
            {
                changes.Add(new AuditChange(name, value, value));
            }
        }

        return changes;
    }

    private static List<AuditChange> Snapshot(EntityEntry entry, AuditRule rule, bool removed)
    {
        var key = entry.Metadata.FindPrimaryKey()?.Properties;
        var changes = new List<AuditChange>();
        foreach (var property in entry.Properties)
        {
            var name = property.Metadata.Name;
            var isId = name == rule.IdProperty || (key is { Count: 1 } && key[0] == property.Metadata);
            if (!isId && !rule.Ignores(name)
                && AuditChanges.Value(
                    name, removed ? property.OriginalValue : property.CurrentValue, rule.Hides(name), removed) is { } change)
            {
                changes.Add(change);
            }
        }

        return changes;
    }

    private static string? Key(EntityEntry entry, AuditRule rule)
    {
        if (rule.IdProperty is { } name)
        {
            return AuditChanges.Format(entry.Property(name).CurrentValue);
        }

        var key = entry.Metadata.FindPrimaryKey();
        return key is null
            ? null
            : string.Join('/', key.Properties.Select(p => AuditChanges.Format(entry.Property(p.Name).CurrentValue)));
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Nie udało się zapisać wpisów audytu dla dodanych danych.")]
    private static partial void LogLost(ILogger logger, Exception exception);

    private sealed record Added(EntityEntry Entry, AuditRule Rule, string? UserId, DateTimeOffset At);
}
