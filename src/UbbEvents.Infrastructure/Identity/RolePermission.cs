namespace UbbEvents.Infrastructure.Identity;

public sealed class RolePermission
{
    public string RoleId { get; set; } = string.Empty;
    public string Permission { get; set; } = string.Empty;
}