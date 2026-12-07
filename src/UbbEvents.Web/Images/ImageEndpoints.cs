using UbbEvents.Application.Images;

namespace UbbEvents.Web.Images;

public static class ImageEndpoints
{
    public static void MapImages(this IEndpointRouteBuilder app) =>
        app.MapGet("/images/{id:guid}/{width:int}.webp", GetAsync).AllowAnonymous();

    private static async Task<IResult> GetAsync(Guid id, int width, HttpContext http, GetImage getImage, CancellationToken ct)
    {
        if (await getImage.ExecuteAsync(id, width, ct) is not { } image)
        {
            return Results.NotFound();
        }

        http.Response.Headers.CacheControl = image.IsPublic ? "public, max-age=31536000, immutable" : "private, no-store";
        return Results.Stream(image.Content, "image/webp");
    }
}