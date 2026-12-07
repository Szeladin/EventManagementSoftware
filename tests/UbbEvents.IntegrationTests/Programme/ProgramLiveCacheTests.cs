using UbbEvents.Infrastructure.Programme;
using UbbEvents.Web.Components.Pages.Programme;

namespace UbbEvents.IntegrationTests.Programme;

public sealed class ProgramLiveCacheTests : IDisposable
{
    private readonly PlacesChanges changes = new();
    private readonly ProgramLiveCache cache;
    private int created;

    public ProgramLiveCacheTests() => cache = new ProgramLiveCache(changes);

    public void Dispose() => cache.Dispose();

    [Fact]
    public async Task FragmentAskedForByManyIsCreatedOnce()
    {
        var ready = new TaskCompletionSource<string?>();
        var asked = Enumerable.Range(0, 100).Select(_ => cache.GetAsync("a", () =>
        {
            created++;
            return ready.Task;
        })).ToList();
        ready.SetResult("html");

        Assert.All(await Task.WhenAll(asked), html => Assert.Equal("html", html));
        Assert.Equal(1, created);
    }

    [Fact]
    public async Task ChangeOfPlacesOrAnotherKeyCreatesAgain()
    {
        async Task<string?> AskAsync(string key) => await cache.GetAsync(key, () => Task.FromResult<string?>($"{++created}"));

        Assert.Equal("1", await AskAsync("a"));
        Assert.Equal("1", await AskAsync("a"));
        Assert.Equal("2", await AskAsync("b"));
        changes.Notify();
        Assert.Equal("3", await AskAsync("a"));
    }

    [Fact]
    public async Task FailureIsNotRemembered()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.GetAsync("a", () => throw new InvalidOperationException()));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => cache.GetAsync("a", () => Task.FromException<string?>(new InvalidOperationException())));

        Assert.Equal("html", await cache.GetAsync("a", () => Task.FromResult<string?>("html")));
    }
}
