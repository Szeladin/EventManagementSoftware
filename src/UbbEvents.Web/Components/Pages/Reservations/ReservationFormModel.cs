using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using UbbEvents.Application.Reservations;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;
using VM = UbbEvents.Web.Resources.ValidationMessages;

namespace UbbEvents.Web.Components.Pages.Reservations;

public sealed class ReservationFormModel : IValidatableObject
{
    public ReservationKind Kind { get; set; }

    [Display(Name = nameof(VM.Field_Participants), ResourceType = typeof(VM))]
    public int Participants { get; set; } = 1;

    [Display(Name = nameof(VM.Field_Guardians), ResourceType = typeof(VM))]
    public int Guardians { get; set; }

    [StringLength(Reservation.InstitutionNameMaxLength, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.StringLength))]
    [Display(Name = nameof(VM.Field_InstitutionName), ResourceType = typeof(VM))]
    public string? InstitutionName { get; set; }

    [StringLength(Reservation.InstitutionAddressMaxLength, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.StringLength))]
    [Display(Name = nameof(VM.Field_InstitutionAddress), ResourceType = typeof(VM))]
    public string? InstitutionAddress { get; set; }

    [StringLength(Reservation.GroupDescriptionMaxLength, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.StringLength))]
    [Display(Name = nameof(VM.Field_GroupDescription), ResourceType = typeof(VM))]
    public string? GroupDescription { get; set; }

    public bool NeedsBusParking { get; set; }

    [Range(typeof(bool), "true", "true", ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.ClauseRequired))]
    public bool ClauseAccepted { get; set; }

    public bool IsGroup => Kind == ReservationKind.Group;

    public static ReservationFormModel From(MyReservationRow row) => new()
    {
        Kind = row.Kind,
        Participants = row.Participants,
        Guardians = row.Guardians,
        InstitutionName = row.InstitutionName,
        InstitutionAddress = row.InstitutionAddress,
        GroupDescription = row.GroupDescription,
        NeedsBusParking = row.NeedsBusParking,
        ClauseAccepted = true,
    };

    public int Places => IsGroup ? Participants + Guardians : Participants;

    public ReservationDetails ToDetails() => IsGroup
        ? new ReservationDetails(Kind, Participants, Guardians, InstitutionName, InstitutionAddress, GroupDescription, NeedsBusParking)
        : new ReservationDetails(Kind, Participants);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var most = IsGroup ? Slot.MaxCapacity : Reservation.MaxPrivateParticipants;
        if (Participants < 1 || Participants > most)
        {
            yield return Range(VM.Field_Participants, 1, most, nameof(Participants));
        }

        if (!IsGroup)
        {
            yield break;
        }

        if (Guardians < 0 || Guardians > Slot.MaxCapacity - Participants)
        {
            yield return Range(VM.Field_Guardians, 0, Math.Max(0, Slot.MaxCapacity - Participants), nameof(Guardians));
        }

        if (string.IsNullOrWhiteSpace(InstitutionName))
        {
            yield return new ValidationResult(string.Format(CultureInfo.CurrentCulture, CompositeFormat.Parse(VM.Required), VM.Field_InstitutionName), [nameof(InstitutionName)]);
        }
    }

    private static ValidationResult Range(string field, int min, int max, string member) =>
        new(string.Format(CultureInfo.CurrentCulture, CompositeFormat.Parse(VM.Range), field, min, max), [member]);
}