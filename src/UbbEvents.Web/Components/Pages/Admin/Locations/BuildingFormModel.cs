using System.ComponentModel.DataAnnotations;
using UbbEvents.Application.Locations;
using UbbEvents.Domain.Locations;
using VM = UbbEvents.Web.Resources.ValidationMessages;

namespace UbbEvents.Web.Components.Pages.Admin.Locations;

public sealed class BuildingFormModel
{
    [Required(ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Required))]
    [StringLength(Building.NameMaxLength, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.MaxLength))]
    [Display(Name = nameof(VM.Field_BuildingName), ResourceType = typeof(VM))]
    public string Name { get; set; } = "";

    [StringLength(Building.AddressMaxLength, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.MaxLength))]
    [Display(Name = nameof(VM.Field_Address), ResourceType = typeof(VM))]
    public string? Address { get; set; }

    public static BuildingFormModel From(BuildingItem item) => new() { Name = item.Name, Address = item.Address };

    public BuildingInput ToInput(int? id) => new(id, Name, Address);
}