using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using UbbEvents.Application.Accounts;
using UbbEvents.Domain.Accounts;
using UbbEvents.Web.Security;

namespace UbbEvents.IntegrationTests.Web;

public sealed class AccessHandlerTests
{
    private sealed class FakeRoles : IRoleAccessProvider
    {
        private static readonly RoleAccess[] All =
        [
            RoleAccess.Create("Coordinator", requiresTwoFactor: true, isScoped: false, [Permissions.ManageDictionaries]),
            RoleAccess.Create("Caretaker", requiresTwoFactor: false, isScoped: false, [Permissions.ManageLocations]),
            RoleAccess.Create(BuiltInRoles.User, requiresTwoFactor: false, isScoped: false, []),
        ];

        public ValueTask<IReadOnlyList<RoleAccess>> GetAsync(IEnumerable<string> roleNames, CancellationToken ct = default) =>
            ValueTask.FromResult<IReadOnlyList<RoleAccess>>([.. All.Where(r => roleNames.Contains(r.Name))]);

        public void Invalidate()
        {
        }
    }

    private static ClaimsPrincipal User(bool twoFactor, params string[] roles)
    {
        var claims = roles.Select(r => new Claim(ClaimTypes.Role, r)).ToList();
        if (twoFactor)
        {
            claims.Add(new Claim("amr", "mfa"));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    private static async Task<bool> GrantedAsync(ClaimsPrincipal user, params string[] permissions)
    {
        var requirement = new AccessRequirement(permissions);
        var context = new AuthorizationHandlerContext([requirement], user, null);
        await new AccessHandler(new FakeRoles()).HandleAsync(context);
        return context.HasSucceeded;
    }

    [Fact]
    public async Task PermissionOfTwoFactorRoleNeedsTwoFactorSession()
    {
        Assert.False(await GrantedAsync(User(false, "Coordinator"), Permissions.ManageDictionaries));
        Assert.True(await GrantedAsync(User(true, "Coordinator"), Permissions.ManageDictionaries));
    }

    [Fact]
    public async Task RoleWithoutTwoFactorWorksWithPasswordOnly()
    {
        Assert.True(await GrantedAsync(User(false, "Caretaker"), Permissions.ManageLocations));
        Assert.False(await GrantedAsync(User(false, "Caretaker"), Permissions.ManageDictionaries));
    }

    [Fact]
    public async Task PanelNeedsAnyPermission()
    {
        Assert.False(await GrantedAsync(User(true, BuiltInRoles.User)));
        Assert.True(await GrantedAsync(User(false, BuiltInRoles.User, "Caretaker")));
    }

    [Fact]
    public async Task AnonymousVisitorIsNeverGranted()
    {
        Assert.False(await GrantedAsync(new ClaimsPrincipal(new ClaimsIdentity()), Permissions.ManageLocations));
    }
}
