using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using UbbEvents.Domain.Audit;

namespace UbbEvents.Infrastructure.Audit;

public static class AuditJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static readonly ValueConverter<IReadOnlyList<AuditChange>?, string> Converter = new(
        changes => Write(changes!),
        json => Read(json));

    public static readonly ValueComparer<IReadOnlyList<AuditChange>?> Comparer = new(
        (a, b) => a == null ? b == null : b != null && a.SequenceEqual(b),
        changes => changes == null ? 0 : changes.Count,
        changes => changes == null ? null : changes.ToList());

    public static string Write(IReadOnlyList<AuditChange> changes) =>
        JsonSerializer.Serialize(changes.Select(c => new StoredChange(c.Field, c.Before, c.After, c.Hidden)).ToList(), Options);

    public static IReadOnlyList<AuditChange> Read(string json)
    {
        try
        {
            return [.. (JsonSerializer.Deserialize<List<StoredChange>>(json, Options) ?? [])
                .Select(s => new AuditChange(s.Field, s.Before, s.After, s.Hidden))];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    internal sealed record StoredChange(
        [property: JsonPropertyName("f")] string Field,
        [property: JsonPropertyName("b")] string? Before = null,
        [property: JsonPropertyName("a")] string? After = null,
        [property: JsonPropertyName("h")] bool Hidden = false);
}
