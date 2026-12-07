using System.Globalization;

namespace UbbEvents.Domain.Audit;

public sealed record AuditChange(string Field, string? Before = null, string? After = null, bool Hidden = false);

public static class AuditChanges
{
    public const int MaxValueLength = 200;

    public static string? Format(object? value) => value switch
    {
        null => null,
        string text => text.Length <= MaxValueLength ? text : text[..MaxValueLength] + "…",
        bool flag => flag ? "true" : "false",
        Enum => value.ToString(),
        DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        TimeOnly time => time.ToString("HH:mm", CultureInfo.InvariantCulture),
        DateTimeOffset moment => moment.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture),
        DateTime moment => moment.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        byte[] => null,
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };

    public static AuditChange? Changed(string field, object? before, object? after, bool hidden)
    {
        if (Same(before, after))
        {
            return null;
        }

        return hidden ? new AuditChange(field, Hidden: true) : new AuditChange(field, Format(before), Format(after));
    }

    public static AuditChange? Value(string field, object? value, bool hidden, bool removed = false)
    {
        if (value is null or "" or byte[])
        {
            return null;
        }

        if (hidden)
        {
            return new AuditChange(field, Hidden: true);
        }

        return removed ? new AuditChange(field, Before: Format(value)) : new AuditChange(field, After: Format(value));
    }

    public static IReadOnlyList<AuditChange> Details(params (string Field, object? Value)[] details) =>
        [.. details.Select(d => Value(d.Field, d.Value, hidden: false)).OfType<AuditChange>()];

    private static bool Same(object? before, object? after) => (before, after) switch
    {
        (null, null) => true,
        (null, _) or (_, null) => false,
        (byte[] x, byte[] y) => x.AsSpan().SequenceEqual(y),
        _ => before.Equals(after),
    };
}