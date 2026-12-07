using System.ComponentModel.DataAnnotations;
using UbbEvents.Application.Configuration;
using UbbEvents.Domain.Configuration;
using VM = UbbEvents.Web.Resources.ValidationMessages;

namespace UbbEvents.Web.Components.Pages.Admin.Settings;

public sealed class AppSettingsFormModel
{
    [Range(1, AppSettings.MaxAnonymizationDays, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Range))]
    [Display(Name = nameof(VM.Field_AnonymizationDays), ResourceType = typeof(VM))]
    public int AnonymizationDaysAfterEdition { get; set; }

    [Range(1, AppSettings.MaxAuditRetentionMonths, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Range))]
    [Display(Name = nameof(VM.Field_AuditRetentionMonths), ResourceType = typeof(VM))]
    public int AuditRetentionMonths { get; set; }

    [Range(AppSettings.MinInactiveMonths, AppSettings.MaxInactiveMonths, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Range))]
    [Display(Name = nameof(VM.Field_InactiveAccountMonths), ResourceType = typeof(VM))]
    public int InactiveAccountMonths { get; set; }

    [Range(AppSettings.MinInactiveDeletionDays, AppSettings.MaxInactiveDeletionDays, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Range))]
    [Display(Name = nameof(VM.Field_InactiveDeletionDays), ResourceType = typeof(VM))]
    public int InactiveDeletionDays { get; set; }

    public string? RowVersion { get; set; }

    public static AppSettingsFormModel From(AppSettingsItem item) => new()
    {
        AnonymizationDaysAfterEdition = item.AnonymizationDaysAfterEdition,
        AuditRetentionMonths = item.AuditRetentionMonths,
        InactiveAccountMonths = item.InactiveAccountMonths,
        InactiveDeletionDays = item.InactiveDeletionDays,
        RowVersion = item.RowVersion,
    };

    public AppSettingsItem ToItem() => new(
        AnonymizationDaysAfterEdition, AuditRetentionMonths, InactiveAccountMonths, InactiveDeletionDays, RowVersion);
}