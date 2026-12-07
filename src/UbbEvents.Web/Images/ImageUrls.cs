using UbbEvents.Domain.Images;

namespace UbbEvents.Web.Images;

public static class ImageUrls
{
    public static string Src(Guid id, ImageSizes size) => $"images/{id:N}/{ImageRules.WidthOf(size)}.webp";

    public static string SrcSet(Guid id, bool large) =>
        $"{Src(id, ImageSizes.Small)} {ImageRules.SmallWidth}w, {Src(id, ImageSizes.Medium)} {ImageRules.MediumWidth}w"
        + (large ? $", {Src(id, ImageSizes.Large)} {ImageRules.LargeWidth}w" : string.Empty);
}