using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UbbEvents.Application.Images;
using UbbEvents.Domain.Images;

namespace UbbEvents.Infrastructure.Images;

public sealed partial class ImageFiles(
    IOptions<ImageOptions> options, IHostEnvironment environment, ILogger<ImageFiles> logger) : IImageFiles
{
    private readonly string root = options.Value.Folder(environment.ContentRootPath);

    public async Task SaveAsync(Guid id, IReadOnlyList<ImageVariant> variants, CancellationToken ct = default)
    {
        var folder = Folder(id);
        Directory.CreateDirectory(folder);
        foreach (var variant in variants)
        {
            var target = FileOf(id, variant.Size);
            var temporary = target + ".tmp";
            await File.WriteAllBytesAsync(temporary, variant.Content, ct);
            File.Move(temporary, target, overwrite: true);
        }
    }

    public Stream? Open(Guid id, ImageSizes size)
    {
        var file = FileOf(id, size);
        return File.Exists(file)
            ? new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 64 * 1024, useAsync: true)
            : null;
    }

    public void Delete(Guid id)
    {
        var folder = Folder(id);
        if (!Directory.Exists(folder))
        {
            return;
        }

        foreach (var file in Directory.GetFiles(folder))
        {
            TryDelete(id, () => File.Delete(file));
        }

        TryDelete(id, () => Directory.Delete(folder));
    }

    private void TryDelete(Guid id, Action delete)
    {
        try
        {
            delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogDeleteFailed(logger, ex, id);
        }
    }

    private string Folder(Guid id) => System.IO.Path.Combine(root, id.ToString("N"));

    private string FileOf(Guid id, ImageSizes size) =>
        System.IO.Path.Combine(Folder(id), $"{ImageRules.WidthOf(size)}.webp");

    [LoggerMessage(Level = LogLevel.Warning, Message = "Nie udało się usunąć plików zdjęcia {Id}.")]
    private static partial void LogDeleteFailed(ILogger logger, Exception ex, Guid id);
}