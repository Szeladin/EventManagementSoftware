using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Infrastructure.Security;
using UbbEvents.IntegrationTests.Database;
using UbbEvents.IntegrationTests.WebApp;

namespace UbbEvents.IntegrationTests.Architecture;

[Collection(AppCollection.Name)]
public sealed class UseCaseGuardTests(AppFactory factory)
{
    private static List<(Type Type, UseCaseAccessAttribute Access)> UseCases() =>
        [.. typeof(Result).Assembly.GetTypes()
            .Select(type => (type, type.GetCustomAttribute<UseCaseAccessAttribute>()!))
            .Where(item => item.Item2 is not null and not AnonymousAttribute)];

    private async Task<bool> DeniedAsync(Type type, IDisposable actor)
    {
        using (actor)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var constructor = type.GetConstructors().Single();
            var useCase = constructor.Invoke([.. constructor.GetParameters().Select(p => scope.ServiceProvider.GetRequiredService(p.ParameterType))]);
            var execute = type.GetMethod("ExecuteAsync")!;
            var arguments = execute.GetParameters()
                .Select(p => p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null)
                .ToArray();
            try
            {
                await (Task)execute.Invoke(useCase, arguments)!;
                return false;
            }
            catch (AccessDeniedException)
            {
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    private async Task<List<string>> OpenAsync(IEnumerable<Type> types, Func<IDisposable> actor)
    {
        var open = new List<string>();
        foreach (var type in types)
        {
            if (!await DeniedAsync(type, actor()))
            {
                open.Add(type.Name);
            }
        }

        return open;
    }

    [LocalDbFact]
    public void EveryProtectedUseCaseTakesTheGuardItself()
    {
        Assert.Empty(UseCases()
            .Where(u => u.Type.GetConstructors().Single().GetParameters().All(p => p.ParameterType != typeof(AccessGuard)))
            .Select(u => u.Type.Name));
    }

    [LocalDbFact]
    public async Task GuestRunsOnlyAnonymousUseCases()
    {
        Assert.NotEmpty(UseCases());
        Assert.Empty(await OpenAsync(UseCases().Select(u => u.Type), () => ActorContext.Use((string?)null)));
    }

    [LocalDbFact]
    public async Task SystemRunsOnlyInternalUseCases()
    {
        var types = UseCases().Where(u => u.Access is not InternalOnlyAttribute).Select(u => u.Type);

        Assert.Empty(await OpenAsync(types, TestActors.AsSystem));
    }

    [LocalDbFact]
    public async Task InternalUseCasesRunOnlyAsSystem()
    {
        var types = UseCases().Where(u => u.Access is InternalOnlyAttribute).Select(u => u.Type).ToList();

        Assert.Equal(8, types.Count);
        Assert.Empty(await OpenAsync(types, () => TestActors.AsAdmin()));
    }

    [LocalDbFact]
    public async Task EveryUseCaseNeedsExactlyItsDeclaredAccess()
    {
        var open = new List<string>();
        foreach (var (type, access) in UseCases())
        {
            string[]? permissions = access switch
            {
                RequiresAdminAttribute => [],
                RequiresPermissionAttribute one => [one.Permission],
                RequiresAnyPermissionAttribute any => [.. any.Permissions],
                _ => null,
            };
            if (permissions is null)
            {
                continue;
            }

            var role = await TestRoles.WithoutAsync(factory.Services, permissions);
            var actor = new Actor("bez-uprawnienia", [BuiltInRoles.User, role], HasTwoFactor: true);
            open.AddRange(await OpenAsync([type], () => ActorContext.Use(actor)));
        }

        Assert.Empty(open);
    }
}
