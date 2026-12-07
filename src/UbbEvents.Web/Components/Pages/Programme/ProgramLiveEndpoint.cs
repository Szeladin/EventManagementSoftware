using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using UbbEvents.Application.Programme;

namespace UbbEvents.Web.Components.Pages.Programme;

public static class ProgramLiveEndpoint
{
    public static void MapProgramLive(this IEndpointRouteBuilder app)
    {
        app.MapGet("/wydarzenie/{editionId:int}/miejsca", GetAsync).AllowAnonymous();
        app.MapGet("/program/zajecia/{offerId:int}/miejsca", ActivityAsync).AllowAnonymous();
        app.MapGet("/program/sciezka/{pathId:int}/miejsca", PathAsync).AllowAnonymous();
        app.MapGet(PlacesStream.Path, StreamAsync).AllowAnonymous();
    }

    private static IResult StreamAsync(HttpContext http, PlacesStream stream)
    {
        var address = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (!stream.TryEnter(address))
        {
            return Results.NoContent();
        }

        http.Response.OnCompleted(() =>
        {
            stream.Leave(address);
            return Task.CompletedTask;
        });
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["X-Accel-Buffering"] = "no";
        return TypedResults.ServerSentEvents(stream.ReadAsync(http.RequestAborted));
    }

    private static Task<IResult> ActivityAsync(
        int offerId, HttpContext http, GetProgramActivity activity, HtmlRenderer renderer, ProgramLiveCache cache) =>
        FragmentAsync(http, cache, $"activity|{offerId}", async () => await activity.ExecuteAsync(offerId) is { } found
            ? await RenderAsync<ActivityTerms>(renderer, nameof(ActivityTerms.Activity), found)
            : null);

    private static Task<IResult> PathAsync(
        int pathId, HttpContext http, GetProgramPath path, HtmlRenderer renderer, ProgramLiveCache cache) =>
        FragmentAsync(http, cache, $"path|{pathId}", async () => await path.ExecuteAsync(pathId) is { } found
            ? await RenderAsync<PathBooking>(renderer, nameof(PathBooking.View), found)
            : null);

    private static async Task<IResult> FragmentAsync(HttpContext http, ProgramLiveCache cache, string key, Func<Task<string?>> create)
    {
        var html = await cache.GetAsync($"{key}|{CultureInfo.CurrentUICulture.Name}", create);
        http.Response.Headers.CacheControl = "no-store";
        return html is null ? Results.NotFound() : Results.Content(html, "text/html; charset=utf-8");
    }

    private static Task<string> RenderAsync<T>(HtmlRenderer renderer, string name, object value)
        where T : IComponent =>
        renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<T>(ParameterView.FromDictionary(new Dictionary<string, object?> { [name] = value }))).ToHtmlString());

    private static async Task<IResult> GetAsync(
        int editionId, HttpContext http, GetProgram program, HtmlRenderer renderer, ProgramLiveCache cache,
        string? @event, string? day, string? type, string? group, string? field, string? unit, string? q, string? scope,
        string? view, string? layout)
    {
        var chosen = ProgramView.ParseDay(day);
        var calendar = ProgramView.KnownView(view) is not null;
        var together = ProgramView.KnownLayout(layout) is not null;
        var requested = ProgramView.Filter(
            calendar ? null : chosen, ProgramView.Number(unit), ProgramView.Number(field), ProgramView.Number(type),
            ProgramView.Number(group), q, ProgramView.KnownScope(scope), ProgramView.Number(@event));
        var filter = requested with { Scope = ProgramScope.All };
        var byType = ProgramView.ByType(type, scope);
        var key = string.Join('|', editionId, filter, chosen, calendar, together, byType);

        return await FragmentAsync(http, cache, key, async () =>
        {
            var page = await program.ExecuteAsync(editionId, filter);
            if (page is null)
            {
                return null;
            }

            var shown = calendar && page.Days.Count > 0
                ? ProgramView.ShownDay(page.Days, chosen, DateOnly.FromDateTime(page.Now))
                : (DateOnly?)null;
            var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(ProgramLive.Page)] = page,
                [nameof(ProgramLive.Day)] = shown,
                [nameof(ProgramLive.Together)] = together,
                [nameof(ProgramLive.ByType)] = byType,
            });
            return await renderer.Dispatcher.InvokeAsync(async () =>
                (await renderer.RenderComponentAsync<ProgramLive>(parameters)).ToHtmlString());
        });
    }
}