using System.Collections;
using System.ComponentModel.DataAnnotations;
using UbbEvents.Application.Offers;
using UbbEvents.Domain.Offers;
using VM = UbbEvents.Web.Resources.ValidationMessages;

namespace UbbEvents.Web.Components.Pages.Offers;

public sealed class OfferFormModel
{
    public bool RequireComplete { get; set; }
    public bool HasSchedule { get; set; } = true;
    public bool HasParticipantLimit { get; set; } = true;

    [Required(ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Required))]
    [Display(Name = nameof(VM.Field_MainEvent), ResourceType = typeof(VM))]
    public int? MainEventId { get; set; }

    [RequiredToSubmit]
    [Display(Name = nameof(VM.Field_ActivityType), ResourceType = typeof(VM))]
    public int? ActivityTypeId { get; set; }

    public int? UnitId { get; set; }

    [RequiredToSubmit]
    [Display(Name = nameof(VM.Field_ScienceField), ResourceType = typeof(VM))]
    public int? ScienceFieldId { get; set; }

    [RequiredToSubmit]
    [Display(Name = nameof(VM.Field_TargetGroup), ResourceType = typeof(VM))]
    public int? TargetGroupId { get; set; }

    [Required(ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Required))]
    [StringLength(Offer.TitleMaxLength, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.MaxLength))]
    [Display(Name = nameof(VM.Field_Title), ResourceType = typeof(VM))]
    public string? Title { get; set; }

    [RequiredToSubmit]
    [StringLength(Offer.DescriptionMaxLength, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.MaxLength))]
    [Display(Name = nameof(VM.Field_OfferDescription), ResourceType = typeof(VM))]
    public string? Description { get; set; }

    [RequiredToSubmit]
    [RangeWhenApplicable(Offer.MinDurationMinutes, Offer.MaxDurationMinutes, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Range))]
    [Display(Name = nameof(VM.Field_DurationMinutes), ResourceType = typeof(VM))]
    public int? DurationMinutes { get; set; }

    [RequiredToSubmit]
    [RangeWhenApplicable(1, Offer.MaxRepetitions, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Range))]
    [Display(Name = nameof(VM.Field_Repetitions), ResourceType = typeof(VM))]
    public int? Repetitions { get; set; }

    [RequiredToSubmit]
    [RangeWhenApplicable(1, Offer.MaxParticipantsLimit, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Range))]
    [Display(Name = nameof(VM.Field_MaxParticipants), ResourceType = typeof(VM))]
    public int? MaxParticipants { get; set; }

    public int? PreferredLocationId { get; set; }

    [StringLength(Offer.MaterialsNoteMaxLength, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.MaxLength))]
    [Display(Name = nameof(VM.Field_MaterialsNote), ResourceType = typeof(VM))]
    public string? MaterialsNote { get; set; }

    [RequiredToSubmit(ErrorMessageResourceName = nameof(VM.LeaderRequired))]
    [Display(Name = nameof(VM.Field_Leaders), ResourceType = typeof(VM))]
    public List<OfferLeaderModel> Leaders { get; } = [];

    public List<OfferEquipmentModel> Equipment { get; } = [];
    public Guid? ImageId { get; set; }

    public bool IsApplicable(string? member) => member switch
    {
        nameof(DurationMinutes) or nameof(Repetitions) => HasSchedule,
        nameof(MaxParticipants) => HasParticipantLimit,
        _ => true,
    };

    public void Fill(OfferDetails offer, ActivityTypeOption? type)
    {
        var content = offer.Content;
        MainEventId = content.MainEventId;
        ActivityTypeId = content.ActivityTypeId;
        UnitId = content.UnitId;
        ScienceFieldId = content.ScienceFieldId;
        TargetGroupId = content.TargetGroupId;
        Title = content.Title;
        Description = content.Description;
        DurationMinutes = content.DurationMinutes;
        Repetitions = content.Repetitions;
        MaxParticipants = content.MaxParticipants;
        PreferredLocationId = content.PreferredLocationId;
        MaterialsNote = content.MaterialsNote;
        ImageId = content.ImageId;
        HasSchedule = type?.HasSchedule ?? true;
        HasParticipantLimit = type?.HasParticipantLimit ?? true;

        var change = offer.PendingChange?.Proposed;
        if (change is not null)
        {
            Title = change.Title;
            Description = change.Description ?? Description;
            ScienceFieldId = change.ScienceFieldId ?? ScienceFieldId;
            TargetGroupId = change.TargetGroupId ?? TargetGroupId;
            DurationMinutes = change.DurationMinutes;
            Repetitions = change.Repetitions;
            MaxParticipants = change.MaxParticipants;
            PreferredLocationId = change.PreferredLocationId;
            MaterialsNote = change.MaterialsNote;
            ImageId = change.ImageId;
        }

        foreach (var leader in change?.Leaders ?? offer.Leaders)
        {
            Leaders.Add(new OfferLeaderModel { Id = leader.Id, FirstName = leader.FirstName, LastName = leader.LastName, Email = leader.Email });
        }

        foreach (var item in change?.Equipment ?? offer.Equipment)
        {
            if (Equipment.FirstOrDefault(e => e.Id == item.EquipmentTypeId) is { } row)
            {
                row.Selected = true;
                row.Quantity = item.Quantity;
            }
        }
    }

    public OfferInput ToInput(int? id, string? rowVersion) => new(
        id,
        rowVersion,
        new OfferContent(
            MainEventId!.Value,
            ActivityTypeId,
            UnitId,
            ScienceFieldId,
            TargetGroupId,
            Title!,
            Description,
            HasSchedule ? DurationMinutes : null,
            HasSchedule ? Repetitions : null,
            HasParticipantLimit ? MaxParticipants : null,
            PreferredLocationId,
            MaterialsNote,
            ImageId),
        [.. Leaders.Select(l => new OfferLeaderData(l.Id, l.FirstName!, l.LastName!, l.Email!))],
        [.. Equipment
            .Where(e => e.Selected)
            .Select(e => new OfferEquipmentData(e.Id, Math.Clamp(e.Quantity ?? 1, 1, OfferEquipment.MaxQuantity)))]);
}

public sealed class OfferLeaderModel
{
    public int? Id { get; set; }

    [Required(ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Required))]
    [StringLength(OfferLeader.NameMaxLength, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.MaxLength))]
    [Display(Name = nameof(VM.Field_FirstName), ResourceType = typeof(VM))]
    public string? FirstName { get; set; }

    [Required(ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Required))]
    [StringLength(OfferLeader.NameMaxLength, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.MaxLength))]
    [Display(Name = nameof(VM.Field_LastName), ResourceType = typeof(VM))]
    public string? LastName { get; set; }

    [Required(ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Required))]
    [EmailAddress(ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.EmailAddress))]
    [StringLength(OfferLeader.EmailMaxLength, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.MaxLength))]
    [Display(Name = nameof(VM.Field_Email), ResourceType = typeof(VM))]
    public string? Email { get; set; }
}

public sealed class OfferEquipmentModel(int id, string name)
{
    public int Id { get; } = id;
    public string Name { get; } = name;
    public bool Selected { get; set; }
    public int? Quantity { get; set; } = 1;
}

[AttributeUsage(AttributeTargets.Property)]
public sealed class RequiredToSubmitAttribute : ValidationAttribute
{
    public RequiredToSubmitAttribute()
    {
        ErrorMessageResourceType = typeof(VM);
        ErrorMessageResourceName = nameof(VM.Required);
    }

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        var model = (OfferFormModel)validationContext.ObjectInstance;
        if (!model.RequireComplete || !model.IsApplicable(validationContext.MemberName))
        {
            return ValidationResult.Success;
        }

        var missing = value is null || (value is string text && string.IsNullOrWhiteSpace(text)) || value is ICollection { Count: 0 };
        return missing
            ? new ValidationResult(FormatErrorMessage(validationContext.DisplayName), [validationContext.MemberName!])
            : ValidationResult.Success;
    }
}

[AttributeUsage(AttributeTargets.Property)]
public sealed class RangeWhenApplicableAttribute(int minimum, int maximum) : RangeAttribute(minimum, maximum)
{
    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext) =>
        ((OfferFormModel)validationContext.ObjectInstance).IsApplicable(validationContext.MemberName)
            ? base.IsValid(value, validationContext)
            : ValidationResult.Success;
}
