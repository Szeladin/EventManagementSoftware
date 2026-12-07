using UbbEvents.Application.Offers;

namespace UbbEvents.Infrastructure.Offers;

public sealed class CommentSignals : ICommentSignals
{
    private readonly Lock sync = new();
    private readonly Dictionary<int, List<Subscription>> subscriptions = [];

    public int Followed
    {
        get
        {
            lock (sync)
            {
                return subscriptions.Count;
            }
        }
    }

    public void Notify(int offerId)
    {
        Subscription[] current;
        lock (sync)
        {
            current = subscriptions.TryGetValue(offerId, out var found) ? [.. found] : [];
        }

        foreach (var subscription in current)
        {
            subscription.Added();
        }
    }

    public IDisposable Subscribe(int offerId, Action added)
    {
        var subscription = new Subscription(this, offerId, added);
        lock (sync)
        {
            if (!subscriptions.TryGetValue(offerId, out var found))
            {
                subscriptions[offerId] = found = [];
            }

            found.Add(subscription);
        }

        return subscription;
    }

    private void Remove(Subscription subscription)
    {
        lock (sync)
        {
            if (subscriptions.TryGetValue(subscription.OfferId, out var found) && found.Remove(subscription) && found.Count == 0)
            {
                subscriptions.Remove(subscription.OfferId);
            }
        }
    }

    private sealed class Subscription(CommentSignals owner, int offerId, Action added) : IDisposable
    {
        public int OfferId { get; } = offerId;
        public Action Added { get; } = added;

        public void Dispose() => owner.Remove(this);
    }
}
