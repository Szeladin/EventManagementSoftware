using System.ComponentModel.DataAnnotations;
using UbbEvents.Application.Editions;
using UbbEvents.Domain.Editions;
using VM = UbbEvents.Web.Resources.ValidationMessages;

namespace UbbEvents.Web.Components.Pages.Admin.Editions;

public sealed class EditionFormModel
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

    public string? RowVersion { get; set; }

    public static EditionFormModel From(EditionDetails edition) => new()
    {
        NamePl = edition.NamePl,
        NameEn = edition.NameEn,
        DescriptionPl = edition.DescriptionPl,
        DescriptionEn = edition.DescriptionEn,
        StartDate = edition.StartDate,
        EndDate = edition.EndDate,
        RowVersion = edition.RowVersion,
    };

    public EditionInput ToInput(int? id) =>
        new(id, NamePl, NameEn, DescriptionPl, DescriptionEn, StartDate!.Value, EndDate!.Value, RowVersion);
}