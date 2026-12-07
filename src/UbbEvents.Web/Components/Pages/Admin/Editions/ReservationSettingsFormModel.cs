using System.ComponentModel.DataAnnotations;
using UbbEvents.Application.Editions;
using UbbEvents.Domain.Editions;
using VM = UbbEvents.Web.Resources.ValidationMessages;

namespace UbbEvents.Web.Components.Pages.Admin.Editions;

public sealed class ReservationSettingsFormModel
{
    [Range(0, Edition.MaxSettingDays, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Range))]
    [Display(Name = nameof(VM.Field_ChangeDeadlineDays), ResourceType = typeof(VM))]
    public int ChangeDeadlineDays { get; set; }

    [Range(0, Edition.MaxSettingDays, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Range))]
    [Display(Name = nameof(VM.Field_ReminderDaysBefore), ResourceType = typeof(VM))]
    public int ReminderDaysBefore { get; set; }

    public string? RowVersion { get; set; }

    public static ReservationSettingsFormModel From(EditionDetails edition) => new()
    {
        ChangeDeadlineDays = edition.ChangeDeadlineDays,
        ReminderDaysBefore = edition.ReminderDaysBefore,
        RowVersion = edition.RowVersion,
    };

    public ReservationSettingsInput ToInput(int editionId) => new(editionId, ChangeDeadlineDays, ReminderDaysBefore, RowVersion);
}