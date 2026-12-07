using System.ComponentModel.DataAnnotations;
using UbbEvents.Application.Accounts;
using UbbEvents.Domain.Accounts;
using VM = UbbEvents.Web.Resources.ValidationMessages;

namespace UbbEvents.Web.Components.Pages.Admin.Access;

public sealed class RoleFormModel
{
    [Required(ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.Required))]
    [StringLength(RoleRules.NameMaxLength, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.MaxLength))]
    [Display(Name = nameof(VM.Field_RoleName), ResourceType = typeof(VM))]
    public string? Name { get; set; }

    [StringLength(RoleRules.DescriptionMaxLength, ErrorMessageResourceType = typeof(VM), ErrorMessageResourceName = nameof(VM.MaxLength))]
    [Display(Name = nameof(VM.Field_Description), ResourceType = typeof(VM))]
    public string? Description { get; set; }

    public bool RequiresTwoFactor { get; set; } = true;

    public bool IsScoped { get; set; }

    public List<PermissionChoice> Permissions { get; } = [];

    public static RoleFormModel From(RoleItem? role)
    {
        var model = new RoleFormModel();
        if (role is not null)
        {
            model.Name = role.Name;
            model.Description = role.Description;
            model.RequiresTwoFactor = role.RequiresTwoFactor;
            model.IsScoped = role.IsScoped;
        }

        foreach (var permission in Domain.Accounts.Permissions.All)
        {
            model.Permissions.Add(new PermissionChoice(permission.Key, permission.Group)
            {
                Granted = role?.Permissions.Contains(permission.Key) ?? false,
            });
        }

        return model;
    }

    public RoleDefinition ToDefinition(RoleItem? role) => new(
        role is { IsBuiltIn: true } ? role.Name : Name!,
        Description,
        RequiresTwoFactor,
        IsScoped,
        [.. Permissions.Where(p => p.Granted).Select(p => p.Key)]);
}

public sealed class PermissionChoice(string key, string group)
{
    public string Key { get; } = key;
    public string Group { get; } = group;
    public bool Granted { get; set; }
}