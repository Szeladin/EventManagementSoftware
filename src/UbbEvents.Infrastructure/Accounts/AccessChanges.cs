using System.Collections.Concurrent;
using UbbEvents.Application.Accounts;

namespace UbbEvents.Infrastructure.Accounts;

public sealed class AccessChanges(TimeProvider time) : IAccessChanges
{
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(8);
    public static readonly TimeSpan LongestSession = TimeSpan.FromDays(30);

    private readonly ConcurrentDictionary<string, DateTimeOffset> changedAt = new();
    private readonly DateTimeOffset startedAt = NextFullSecond(time.GetUtcNow());

    public event Action<string, bool>? UserChanged;

    public event Action? RolesChanged;

    public void NotifyUser(string userId, bool sessionEnded)
    {
        var now = time.GetUtcNow();
        foreach (var entry in changedAt.Where(e => e.Value + LongestSession < now))
        {
            changedAt.TryRemove(entry);
        }

        changedAt[userId] = NextFullSecond(now);
        Raise(UserChanged, handler => handler(userId, sessionEnded));
    }

    public void NotifyRoles() => Raise(RolesChanged, handler => handler());

    public bool IsStale(string userId, DateTimeOffset sessionIssuedAt) =>
        sessionIssuedAt <= startedAt || (changedAt.TryGetValue(userId, out var moment) && sessionIssuedAt <= moment);

    private static DateTimeOffset NextFullSecond(DateTimeOffset moment) =>
        moment.AddTicks(-(moment.Ticks % TimeSpan.TicksPerSecond)).AddSeconds(1);

    private static void Raise<T>(T? handlers, Action<T> invoke)
        where T : Delegate
    {
        foreach (var handler in handlers?.GetInvocationList() ?? [])
        {
            try
            {
                invoke((T)handler);
            }
            catch (ObjectDisposedException)
            {
            }
            catch (InvalidOperationException)
            {
            }
        }
    }
}