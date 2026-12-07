using System.ComponentModel.DataAnnotations;
using UbbEvents.Application.Locations;
using UbbEvents.Domain.Locations;
using VM = UbbEvents.Web.Resources.ValidationMessages;

namespace UbbEvents.Web.Components.Pages.Admin.Locations;

public sealed class RoomFormModel
{
    [Required(ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Required))]
    [StringLength(Location.NameMaxLength, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.MaxLength))]
    [Display(Name = nameof(VM.Field_RoomName), ResourceType = typeof(VM))]
    public string Name { get; set; } = "";

    [Range(1, Location.MaxCapacity, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Range))]
    [Display(Name = nameof(VM.Field_Capacity), ResourceType = typeof(VM))]
    public int? Capacity { get; set; }

    public static RoomFormModel From(RoomItem item) => new() { Name = item.Name, Capacity = item.Capacity };

    public RoomInput ToInput(int buildingId, int? id) => new(buildingId, id, Name, Capacity);
}