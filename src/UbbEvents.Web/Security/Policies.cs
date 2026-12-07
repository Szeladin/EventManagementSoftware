using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using UbbEvents.Application.Accounts;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Web.Security;

public static class Policies
{
    public const string Admin = "Admin";
    public const string Panel = "Panel";
    public const string ReviewOffers = "ReviewOffers";
    public static void Configure(AuthorizationBuilder auth)
    {
        auth.SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        auth.AddPolicy(Admin, p => p
            .RequireRole(BuiltInRoles.Admin)
            .RequireClaim("amr", "mfa"));

        auth.AddPolicy(Panel, p => p.AddRequirements(new AccessRequirement()));
        auth.AddPolicy(ReviewOffers, p => p.AddRequirements(new AccessRequirement(Permissions.RecommendOffers, Permissions.DecideOffers)));
        foreach (var permission in Permissions.All)
        {
            auth.AddPolicy(permission.Key, p => p.AddRequirements(new AccessRequirement(permission.Key)));
        }
    }
}

public sealed record AccessRequirement(params string[] Permissions) : IAuthorizationRequirement;

public sealed class AccessHandler(IRoleAccessProvider roles) : AuthorizationHandler<AccessRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, AccessRequirement requirement)
    {
        var user = context.User;
        if (user.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var access = await roles.GetAsync(user.FindAll(ClaimTypes.Role).Select(c => c.Value));
        var twoFactor = user.HasClaim("amr", "mfa");
        var granted = requirement.Permissions.Length == 0
            ? RoleAccess.HasPanelAccess(access, twoFactor)
            : requirement.Permissions.Any(permission => RoleAccess.HasPermission(access, permission, twoFactor));

        if (granted)
        {
            context.Succeed(requirement);
        }
    }
}