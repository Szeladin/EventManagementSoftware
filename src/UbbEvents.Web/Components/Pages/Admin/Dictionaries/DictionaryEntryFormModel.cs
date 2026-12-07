using System.ComponentModel.DataAnnotations;
using UbbEvents.Application.Dictionaries;
using UbbEvents.Domain.Dictionaries;
using VM = UbbEvents.Web.Resources.ValidationMessages;

namespace UbbEvents.Web.Components.Pages.Admin.Dictionaries;

public sealed class DictionaryEntryFormModel
{
    private const int SortStep = 10;

    [Required(ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Required))]
    [StringLength(DictionaryEntry.NameMaxLength, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.MaxLength))]
    [Display(Name = nameof(VM.Field_NamePl), ResourceType = typeof(VM))]
    public string NamePl { get; set; } = "";

    [StringLength(DictionaryEntry.NameMaxLength, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.MaxLength))]
    [Display(Name = nameof(VM.Field_NameEn), ResourceType = typeof(VM))]
    public string? NameEn { get; set; }

    [Range(0, DictionaryEntry.MaxSortOrder, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Range))]
    [Display(Name = nameof(VM.Field_SortOrder), ResourceType = typeof(VM))]
    public int SortOrder { get; set; }

    public bool HasSchedule { get; set; } = true;

    public bool HasParticipantLimit { get; set; } = true;

    public static DictionaryEntryFormModel New(IReadOnlyCollection<DictionaryItem> items) =>
        new() { SortOrder = Math.Min((items.Count == 0 ? 0 : items.Max(i => i.SortOrder)) + SortStep, DictionaryEntry.MaxSortOrder) };

    public static DictionaryEntryFormModel From(DictionaryItem item) => new()
    {
        NamePl = item.NamePl,
        NameEn = item.NameEn,
        SortOrder = item.SortOrder,
        HasSchedule = item.Sections?.HasSchedule ?? true,
        HasParticipantLimit = item.Sections?.HasParticipantLimit ?? true,
    };

    public DictionaryEntryInput ToInput(DictionaryKind kind, int? id) => new(
        kind,
        id,
        NamePl,
        NameEn,
        SortOrder,
        kind == DictionaryKind.ActivityType ? new ActivityTypeSections(HasSchedule, HasParticipantLimit) : null);
}