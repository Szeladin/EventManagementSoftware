using System.ComponentModel.DataAnnotations;
using UbbEvents.Application.Editions;
using UbbEvents.Domain.Editions;
using VM = UbbEvents.Web.Resources.ValidationMessages;

namespace UbbEvents.Web.Components.Pages.Admin.Editions;

public sealed class MainEventFormModel
{
    [Required(ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Required))]
    [StringLength(Edition.NameMaxLength, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.MaxLength))]
    [Display(Name = nameof(VM.Field_NamePl), ResourceType = typeof(VM))]
    public string NamePl { get; set; } = "";

    [StringLength(Edition.NameMaxLength, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.MaxLength))]
    [Display(Name = nameof(VM.Field_NameEn), ResourceType = typeof(VM))]
    public string? NameEn { get; set; }

    [StringLength(Edition.DescriptionMaxLength, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.MaxLength))]
    [Display(Name = nameof(VM.Field_DescriptionPl), ResourceType = typeof(VM))]
    public string? DescriptionPl { get; set; }

    [StringLength(Edition.DescriptionMaxLength, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.MaxLength))]
    [Display(Name = nameof(VM.Field_DescriptionEn), ResourceType = typeof(VM))]
    public string? DescriptionEn { get; set; }

    [Required(ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Required))]
    [Display(Name = nameof(VM.Field_StartDate), ResourceType = typeof(VM))]
    public DateOnly? StartDate { get; set; }

    [Required(ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Required))]
    [Display(Name = nameof(VM.Field_EndDate), ResourceType = typeof(VM))]
    public DateOnly? EndDate { get; set; }

    public static MainEventFormModel New(EditionDetails edition) => new() { StartDate = edition.StartDate, EndDate = edition.EndDate };

    public static MainEventFormModel From(MainEventItem item) => new()
    {
        NamePl = item.NamePl,
        NameEn = item.NameEn,
        DescriptionPl = item.DescriptionPl,
        DescriptionEn = item.DescriptionEn,
        StartDate = item.StartDate,
        EndDate = item.EndDate,
    };

    public MainEventInput ToInput(int editionId, int? id) =>
        new(editionId, id, NamePl, NameEn, DescriptionPl, DescriptionEn, StartDate!.Value, EndDate!.Value);
}