using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace UbbEvents.Infrastructure.Images;

public sealed class ImageFolderCheck(IOptions<ImageOptions> options, IHostEnvironment environment) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var folder = options.Value.Folder(environment.ContentRootPath);
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, $".health-{Guid.NewGuid():N}");
            await using var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            await stream.WriteAsync(new byte[] { 1 }, cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return HealthCheckResult.Unhealthy("Katalog zdjęć nie przyjmuje zapisu.", ex);
        }
    }
}
