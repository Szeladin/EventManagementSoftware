using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using UbbEvents.Application.Images;
using UbbEvents.Domain.Images;
using UbbEvents.Infrastructure.Images;

namespace UbbEvents.IntegrationTests.Images;

public sealed class ImageFilesTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ubb-images-" + Guid.NewGuid().ToString("N"));

    private ImageFiles Files => new(
        Options.Create(new ImageOptions { Path = "store" }), new HostingEnvironment { ContentRootPath = root },
        NullLogger<ImageFiles>.Instance);

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task VariantsAreSavedInFolderOfTheImageAndDeletedTogether()
    {
        var id = Guid.NewGuid();
        await Files.SaveAsync(id, [new ImageVariant(ImageSizes.Small, 400, 225, [1, 2, 3])]);

        Assert.True(File.Exists(Path.Combine(root, "store", id.ToString("N"), "400.webp")));
        using (var stream = Files.Open(id, ImageSizes.Small)!)
        {
            Assert.Equal(3, stream.Length);
        }

        Assert.Null(Files.Open(id, ImageSizes.Medium));
        Files.Delete(id);
        Assert.Null(Files.Open(id, ImageSizes.Small));
        Assert.False(Directory.Exists(Path.Combine(root, "store", id.ToString("N"))));
    }

    [Fact]
    public async Task ImageBeingReadCanBeDeleted()
    {
        var id = Guid.NewGuid();
        await Files.SaveAsync(id, [new ImageVariant(ImageSizes.Small, 400, 225, [1, 2, 3])]);
        using var stream = Files.Open(id, ImageSizes.Small)!;

        Files.Delete(id);

        Assert.Null(Files.Open(id, ImageSizes.Small));
        var content = new byte[3];
        await stream.ReadExactlyAsync(content);
        Assert.Equal([1, 2, 3], content);
    }

    [Fact]
    public async Task LockedFileDoesNotStopDeletingTheOthers()
    {
        var id = Guid.NewGuid();
        await Files.SaveAsync(id, [new ImageVariant(ImageSizes.Small, 400, 225, [1]), new ImageVariant(ImageSizes.Medium, 1200, 675, [2])]);
        var folder = Path.Combine(root, "store", id.ToString("N"));
        var locked = Directory.GetFiles(folder).Order().First();
        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Files.Delete(id);
            Assert.Equal([locked], Directory.GetFiles(folder));
        }

        Files.Delete(id);
        Assert.False(Directory.Exists(folder));
        Files.Delete(id);
    }
}