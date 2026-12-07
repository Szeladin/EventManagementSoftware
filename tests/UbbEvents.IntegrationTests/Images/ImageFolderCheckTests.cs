using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Options;
using UbbEvents.Infrastructure.Images;

namespace UbbEvents.IntegrationTests.Images;

public sealed class ImageFolderCheckTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ubb-health-" + Guid.NewGuid().ToString("N"));

    private async Task<HealthStatus> StatusAsync(string path) => (await new ImageFolderCheck(
        Options.Create(new ImageOptions { Path = path }), new HostingEnvironment { ContentRootPath = root })
        .CheckHealthAsync(new HealthCheckContext())).Status;

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task WritableFolderIsHealthyAndStaysEmpty()
    {
        Assert.Equal(HealthStatus.Healthy, await StatusAsync("store"));

        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(root, "store")));
    }

    [Fact]
    public async Task PathThatIsAFileIsUnhealthy()
    {
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, "store"), "plik");

        Assert.Equal(HealthStatus.Unhealthy, await StatusAsync("store"));
    }
}
