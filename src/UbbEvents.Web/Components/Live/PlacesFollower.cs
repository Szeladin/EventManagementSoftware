using UbbEvents.Application.Programme;

namespace UbbEvents.Web.Components.Live;

public static class PlacesFollower
{
    public const int GatherMilliseconds = 2000;
    public const int SpreadMilliseconds = 1500;

    public static async Task FollowAsync(this IPlacesChanges changes, TimeProvider time, Func<Task> refresh, CancellationToken ct)
    {
        var seen = changes.Version;
        while (!ct.IsCancellationRequested)
        {
            await changes.WaitAsync(seen, ct);
            await Task.Delay(TimeSpan.FromMilliseconds(GatherMilliseconds + Random.Shared.Next(SpreadMilliseconds)), time, ct);
            seen = changes.Version;
            await refresh();
        }
    }
}
