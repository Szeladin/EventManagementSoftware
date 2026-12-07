using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Accounts;

public sealed record RoleDefinition(
    string Name, string? Description, bool RequiresTwoFactor, bool IsScoped, IReadOnlyCollection<string> Permissions);

public static class RoleRules
{
    public const int NameMaxLength = 64;
    public const int DescriptionMaxLength = 300;

    public static bool AlwaysRequiresTwoFactor(string name) =>
        BuiltInRoles.Is(name, BuiltInRoles.Coordinator) || BuiltInRoles.Is(name, BuiltInRoles.ChiefCoordinator);

    public static bool AlwaysScoped(string name) => BuiltInRoles.Is(name, BuiltInRoles.Coordinator);

    public static RoleDefinition Normalize(string? existingName, RoleDefinition input)
    {
        if (existingName is not null && BuiltInRoles.IsLocked(existingName))
        {
            throw new DomainException(DomainErrors.RoleLocked);
        }

        var name = Text.Required(input.Name, NameMaxLength);
        var builtIn = existingName is not null && BuiltInRoles.IsBuiltIn(existingName);
        if (builtIn && name != existingName)
        {
            throw new DomainException(DomainErrors.RoleNameFixed);
        }

        if (!builtIn && BuiltInRoles.IsReserved(name))
        {
            throw new DomainException(DomainErrors.RoleNameReserved);
        }

        var permissions = input.Permissions.Distinct().ToList();
        if (!permissions.All(Permissions.IsKnown))
        {
            throw new DomainException(DomainErrors.UnknownPermission);
        }

        var requiresTwoFactor = input.RequiresTwoFactor || AlwaysRequiresTwoFactor(name);
        var isScoped = input.IsScoped || AlwaysScoped(name);
        return new RoleDefinition(
            name, Text.Optional(input.Description, DescriptionMaxLength), requiresTwoFactor, isScoped, permissions);
    }

    public static void EnsureDeletable(string name, int userCount)
    {
        if (BuiltInRoles.IsBuiltIn(name))
        {
            throw new DomainException(DomainErrors.RoleBuiltIn);
        }

        if (userCount > 0)
        {
            throw new DomainException(DomainErrors.RoleInUse);
        }
    }
}