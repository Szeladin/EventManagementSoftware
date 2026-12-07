using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using UbbEvents.Application.Accounts;
using UbbEvents.Web.Security;

namespace Microsoft.AspNetCore.Routing;

internal static partial class IdentityComponentsEndpointRouteBuilderExtensions
{
    public static IEndpointConventionBuilder MapAdditionalIdentityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var accountGroup = endpoints.MapGroup("/Account");

        accountGroup.MapPost("/Logout", async (
            HttpContext context,
            [FromServices] ISessionSignIn session,
            [FromServices] IAccessChanges changes,
            [FromForm] string? returnUrl) =>
        {
            var userId = context.User.UserId();
            await session.SignOutAsync();
            if (userId is not null)
            {
                context.Response.OnCompleted(() =>
                {
                    changes.NotifyUser(userId, sessionEnded: true);
                    return Task.CompletedTask;
                });
            }

            return TypedResults.LocalRedirect(LocalUrl.Safe("/" + returnUrl?.TrimStart('/')));
        });

        var manageGroup = accountGroup.MapGroup("/Manage").RequireAuthorization();

        var loggerFactory = endpoints.ServiceProvider.GetRequiredService<ILoggerFactory>();
        var downloadLogger = loggerFactory.CreateLogger("DownloadPersonalData");

        manageGroup.MapPost("/DownloadPersonalData", async (
            HttpContext context,
            [FromServices] IAntiforgery antiforgery,
            [FromServices] GetPersonalData personalData) =>
        {
            if (!await antiforgery.IsRequestValidAsync(context))
            {
                return Results.BadRequest();
            }

            if (context.User.UserId() is not { } userId)
            {
                return Results.NotFound();
            }

            LogPersonalDataRequested(downloadLogger, userId);
            var result = await personalData.ExecuteAsync(context.RequestAborted);
            if (!result.Succeeded)
            {
                return Results.NotFound();
            }

            var fileBytes = JsonSerializer.SerializeToUtf8Bytes(result.Value);
            context.Response.Headers.CacheControl = "no-store";
            return TypedResults.File(fileBytes, contentType: "application/json", fileDownloadName: "PersonalData.json");
        });

        return accountGroup;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Konto {UserId} pobiera swoje dane osobowe.")]
    private static partial void LogPersonalDataRequested(ILogger logger, string userId);
}
