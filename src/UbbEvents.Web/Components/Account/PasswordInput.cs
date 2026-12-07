using System.ComponentModel.DataAnnotations;
using VM = UbbEvents.Web.Resources.ValidationMessages;

namespace UbbEvents.Web.Components.Account;

public sealed class PasswordInput
{
    [Required(ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Required))]
    [DataType(DataType.Password)]
    [Display(Name = nameof(VM.Field_Password), ResourceType = typeof(VM))]
    public string Password { get; set; } = "";
}
