using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Accounts;
using UbbEvents.Domain.Accounts;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.WebApp;

internal static class TestRoles
{
    public static async Task<string> CreateAsync(IServiceProvider services, params IEnumerable<string> permissions)
    {
        var name = "Rola " + Guid.NewGuid().ToString("N")[..12];
        await using var scope = services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        var saved = await scope.ServiceProvider.GetRequiredService<SaveRole>()
            .ExecuteAsync(new SaveRoleInput(null, new RoleDefinition(name, null, RequiresTwoFactor: false, IsScoped: false, [.. permissions])));
        Assert.True(saved.Succeeded);
        return name;
    }

    public static Task<string> WithoutAsync(IServiceProvider services, params string[] permissions) =>
        CreateAsync(services, Permissions.All.Select(p => p.Key).Except(permissions));
}
