using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Configuration;

public sealed class AppSettings
{
    public const int SingletonId = 1;
    public const int MaxAnonymizationDays = 365;
    public const int MaxAuditRetentionMonths = 60;
    public const int MinInactiveMonths = 6;
    public const int MaxInactiveMonths = 120;
    public const int MinInactiveDeletionDays = 7;
    public const int MaxInactiveDeletionDays = 365;

    private AppSettings()
    {
    }

    public int Id { get; private set; } = SingletonId;
    public int AnonymizationDaysAfterEdition { get; private set; } = 7;
    public int AuditRetentionMonths { get; private set; } = 1;
    public int InactiveAccountMonths { get; private set; } = 24;
    public int InactiveDeletionDays { get; private set; } = 30;

    public static AppSettings CreateDefault() => new();

    public DateTimeOffset AuditEntriesKeptSince(DateTimeOffset now) => now.AddMonths(-AuditRetentionMonths);

    public DateOnly LastDayToAnonymize(DateOnly today) => today.AddDays(-AnonymizationDaysAfterEdition);

    public DateTimeOffset InactiveBefore(DateTimeOffset now) => now.AddMonths(-InactiveAccountMonths);

    public DateTimeOffset WarnedBefore(DateTimeOffset now) => now.AddDays(-InactiveDeletionDays);

    public DateOnly DeletionDate(DateOnly today) => today.AddDays(InactiveDeletionDays);

    public void Update(int anonymizationDaysAfterEdition, int auditRetentionMonths, int inactiveAccountMonths, int inactiveDeletionDays)
    {
        if (anonymizationDaysAfterEdition is < 1 or > MaxAnonymizationDays
            || auditRetentionMonths is < 1 or > MaxAuditRetentionMonths
            || inactiveAccountMonths is < MinInactiveMonths or > MaxInactiveMonths
            || inactiveDeletionDays is < MinInactiveDeletionDays or > MaxInactiveDeletionDays)
        {
            throw new DomainException(DomainErrors.ValueOutOfRange);
        }

        AnonymizationDaysAfterEdition = anonymizationDaysAfterEdition;
        AuditRetentionMonths = auditRetentionMonths;
        InactiveAccountMonths = inactiveAccountMonths;
        InactiveDeletionDays = inactiveDeletionDays;
    }
}