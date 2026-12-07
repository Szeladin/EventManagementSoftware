using Microsoft.AspNetCore.Identity;

namespace UbbEvents.Infrastructure.Identity;

public class ApplicationRole : IdentityRole
{
    public ApplicationRole()
    {
    }

    public ApplicationRole(string name)
        : base(name)
    {
    }

    public string? Description { get; set; }
    public bool RequiresTwoFactor { get; set; } = true;
    public bool IsScoped { get; set; }
}