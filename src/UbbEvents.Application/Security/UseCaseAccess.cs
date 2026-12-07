namespace UbbEvents.Application.Security;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public abstract class UseCaseAccessAttribute : Attribute;

public sealed class RequiresPermissionAttribute(string permission) : UseCaseAccessAttribute
{
    public string Permission { get; } = permission;
}
public sealed class RequiresAnyPermissionAttribute(params string[] permissions) : UseCaseAccessAttribute
{
    public IReadOnlyList<string> Permissions { get; } = permissions;
}
public sealed class RequiresAdminAttribute : UseCaseAccessAttribute;

public sealed class SignedInAttribute : UseCaseAccessAttribute;

public sealed class AnonymousAttribute : UseCaseAccessAttribute;

public sealed class InternalOnlyAttribute : UseCaseAccessAttribute;
