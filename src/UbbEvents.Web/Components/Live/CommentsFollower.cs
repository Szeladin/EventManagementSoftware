using System.Threading.Channels;
using UbbEvents.Application.Offers;

namespace UbbEvents.Web.Components.Live;

public static class CommentsFollower
{
    public const int GatherMilliseconds = 300;

    public static async Task FollowAsync(
        this ICommentSignals signals, int offerId, TimeProvider time, Func<Task> refresh, CancellationToken ct)
    {
        var waiting = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
        using var subscription = signals.Subscribe(offerId, () => waiting.Writer.TryWrite(true));
        while (await waiting.Reader.WaitToReadAsync(ct))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(GatherMilliseconds), time, ct);
            waiting.Reader.TryRead(out _);
            await refresh();
        }
    }
}
