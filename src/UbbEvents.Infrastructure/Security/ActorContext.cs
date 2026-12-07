using UbbEvents.Application.Accounts;
using UbbEvents.Application.Security;

namespace UbbEvents.Infrastructure.Security;

public static class ActorContext
{
    private static readonly AsyncLocal<State?> Holder = new();

    public static Actor? Current => Holder.Value?.Actor;

    public static bool IsSystem => Holder.Value is { IsSystem: true };

    public static IDisposable Use(Actor? actor) => Use(new State(actor, IsSystem: false));

    public static IDisposable UseSystem() => Use(new State(null, IsSystem: true));

    public static IDisposable Use(string? userId) =>
        Use(string.IsNullOrWhiteSpace(userId) ? null : new Actor(userId, [], HasTwoFactor: false));

    private static Scope Use(State state)
    {
        var previous = Holder.Value;
        Holder.Value = state;
        return new Scope(previous);
    }

    private sealed record State(Actor? Actor, bool IsSystem);

    private sealed class Scope(State? previous) : IDisposable
    {
        public void Dispose() => Holder.Value = previous;
    }
}

public sealed class CurrentActor : ICurrentActor
{
    public Actor? Current => ActorContext.Current;

    public bool IsSystem => ActorContext.IsSystem;
}