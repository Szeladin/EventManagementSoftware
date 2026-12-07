namespace UbbEvents.Infrastructure.Images;

public sealed class ImageOptions
{
    public const string SectionName = "Images";

    public string Path { get; set; } = "App_Data/images";

    public int CleanupMinutes { get; set; } = 60;

    public int UploadsPerHour { get; set; } = 30;

    public string Folder(string contentRoot) => System.IO.Path.GetFullPath(System.IO.Path.Combine(contentRoot, Path));
}