using System.ComponentModel.DataAnnotations;
using UbbEvents.Application.Locations;
using UbbEvents.Domain.Locations;
using VM = UbbEvents.Web.Resources.ValidationMessages;

namespace UbbEvents.Web.Components.Pages.Admin.Editions;

public sealed class PlaceFormModel
{
    [Required(ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Required))]
    [StringLength(Location.NameMaxLength, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.MaxLength))]
    [Display(Name = nameof(VM.Field_PlaceName), ResourceType = typeof(VM))]
    public string Name { get; set; } = "";

    [Range(1, Location.MaxCapacity, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Range))]
    [Display(Name = nameof(VM.Field_Capacity), ResourceType = typeof(VM))]
    public int? Capacity { get; set; }

    public static PlaceFormModel From(TemporaryLocationItem item) => new() { Name = item.Name, Capacity = item.Capacity };

    public TemporaryLocationInput ToInput(int editionId, int? id) => new(editionId, id, Name, Capacity);
}