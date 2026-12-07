using UbbEvents.Web.Components.Layout;

namespace UbbEvents.IntegrationTests.Web;

public sealed class ConnectionTrackerTests
{
    [Fact]
    public async Task RefreshWaitsForTheConnectionAndRunsOnce()
    {
        var tracker = new ConnectionTracker();
        var runs = new List<string>();
        Task Run(string name)
        {
            runs.Add(name);
            return Task.CompletedTask;
        }

        await tracker.WhenConnectedAsync(() => Run("od razu"));
        await tracker.OnConnectionDownAsync(null!, CancellationToken.None);
        await tracker.WhenConnectedAsync(() => Run("pierwsze"));
        await tracker.WhenConnectedAsync(() => Run("drugie"));
        Assert.Equal(["od razu"], runs);

        await tracker.OnConnectionUpAsync(null!, CancellationToken.None);
        await tracker.OnConnectionUpAsync(null!, CancellationToken.None);
        Assert.Equal(["od razu", "drugie"], runs);
    }
}
