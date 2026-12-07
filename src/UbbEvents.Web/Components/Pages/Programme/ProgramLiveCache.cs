using Microsoft.Extensions.Caching.Memory;
using UbbEvents.Application.Programme;

namespace UbbEvents.Web.Components.Pages.Programme;

public sealed class ProgramLiveCache(IPlacesChanges changes) : IDisposable
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(15);

    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 500 });
    private readonly Lock sync = new();

    public async Task<string?> GetAsync(string key, Func<Task<string?>> create)
    {
        var current = $"{changes.Version}|{key}";
        Lazy<Task<string?>> fragment;
        lock (sync)
        {
            fragment = cache.GetOrCreate(current, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = Lifetime;
                entry.Size = 1;
                return new Lazy<Task<string?>>(create);
            })!;
        }

        try
        {
            return await fragment.Value;
        }
        catch
        {
            cache.Remove(current);
            throw;
        }
    }

    public void Dispose() => cache.Dispose();
}
