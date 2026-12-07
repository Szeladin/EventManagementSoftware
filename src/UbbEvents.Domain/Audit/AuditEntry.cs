namespace UbbEvents.Domain.Audit;

public enum AuditAction
{
    Create = 0,
    Update = 1,
    Delete = 2,
    ReadPersonalData = 3,
    Export = 4,
    Login = 5,
    LoginFailed = 6,
    RoleChanged = 7,
    Anonymize = 8,
}

public sealed class AuditEntry
{
    public const int EntityTypeMaxLength = 64;
    public const int EntityIdMaxLength = 128;

    private AuditEntry()
    {
    }

    public long Id { get; private set; }
    public DateTimeOffset At { get; private set; }
    public string? UserId { get; private set; }
    public AuditAction Action { get; private set; }
    public string EntityType { get; private set; } = string.Empty;
    public string? EntityId { get; private set; }
    public IReadOnlyList<AuditChange>? Changes { get; private set; }

    public static AuditEntry Create(
        DateTimeOffset at, string? userId, AuditAction action, string entityType, string? entityId, IReadOnlyList<AuditChange>? changes = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entityType);
        return new AuditEntry
        {
            At = at,
            UserId = string.IsNullOrWhiteSpace(userId) ? null : userId,
            Action = action,
            EntityType = Shorten(entityType, EntityTypeMaxLength),
            EntityId = entityId is null ? null : Shorten(entityId, EntityIdMaxLength),
            Changes = changes is { Count: > 0 } ? changes : null,
        };
    }

    private static string Shorten(string text, int maxLength) => text.Length <= maxLength ? text : text[..maxLength];
}