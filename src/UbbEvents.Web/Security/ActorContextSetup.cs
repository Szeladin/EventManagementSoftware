using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using UbbEvents.Application.Accounts;
using UbbEvents.Infrastructure.Security;

namespace UbbEvents.Web.Security;

public static class ActorContextSetup
{
    public static IApplicationBuilder UseActorContext(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        using (ActorContext.Use(context.User.ToActor()))
        {
            await next(context);
        }
    });
}

public sealed class ActorCircuitHandler(AuthenticationStateProvider authentication) : CircuitHandler
{
    public override Func<CircuitInboundActivityContext, Task> CreateInboundActivityHandler(
        Func<CircuitInboundActivityContext, Task> next) =>
        async context =>
        {
            if (await ActorAsync() is not { } actor)
            {
                await next(context);
                return;
            }

            using (ActorContext.Use(actor))
            {
                await next(context);
            }
        };

    private async Task<Actor?> ActorAsync()
    {
        try
        {
            return (await authentication.GetAuthenticationStateAsync()).User.ToActor();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}