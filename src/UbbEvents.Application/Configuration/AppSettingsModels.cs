namespace UbbEvents.Application.Configuration;

public sealed record AppSettingsItem(
    int AnonymizationDaysAfterEdition,
    int AuditRetentionMonths,
    int InactiveAccountMonths,
    int InactiveDeletionDays,
    string? RowVersion = null);