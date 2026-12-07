using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Web.Identity;

public sealed class AccountClaimsFactory(
    UserManager<ApplicationUser> users, RoleManager<ApplicationRole> roles, IOptions<IdentityOptions> options, AppDbContext db)
    : UserClaimsPrincipalFactory<ApplicationUser, ApplicationRole>(users, roles, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        var name = await db.Accounts.AsNoTracking()
            .Where(a => a.Id == user.Id)
            .Select(a => new { a.FirstName, a.LastName })
            .FirstOrDefaultAsync();
        if (name is not null)
        {
            identity.AddClaim(new Claim(ClaimTypes.GivenName, name.FirstName));
            identity.AddClaim(new Claim(ClaimTypes.Surname, name.LastName));
        }

        return identity;
    }
}
