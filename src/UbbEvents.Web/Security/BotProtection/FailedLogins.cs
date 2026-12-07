using System.Collections.Concurrent;

namespace UbbEvents.Web.Security.BotProtection;

public sealed class FailedLogins(TimeProvider time, int maxAttempts = 5, int lockoutMinutes = 3)
{
    public const int CaptchaAfterFailures = 10;
    public const int CaptchaAfterFailuresPerEmail = 3;
    private const int MaxTracked = 20_000;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(10);
    private readonly ConcurrentDictionary<string, (DateTimeOffset Start, int Count)> failures = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> lockedUntil = new();

    public void Record(HttpContext context, string email)
    {
        var now = time.GetUtcNow();
        RemoveOld(now);
        Add(AddressKey(context), now);
        Add(EmailKey(email), now);

        var pair = PairKey(context, email);
        if (Add(pair, now) >= maxAttempts)
        {
            lockedUntil[pair] = now.AddMinutes(lockoutMinutes);
            failures.TryRemove(pair, out _);
        }
    }

    public void Succeeded(HttpContext context, string email) => failures.TryRemove(PairKey(context, email), out _);

    public bool LockedOut(HttpContext context, string email) =>
        lockedUntil.TryGetValue(PairKey(context, email), out var until) && time.GetUtcNow() < until;

    public bool RequireCaptcha(HttpContext context, string? email = null) =>
        Reached(AddressKey(context), CaptchaAfterFailures)
        || (email is not null && Reached(EmailKey(email), CaptchaAfterFailuresPerEmail));

    private void RemoveOld(DateTimeOffset now)
    {
        if (failures.Count + lockedUntil.Count <= MaxTracked)
        {
            return;
        }

        foreach (var (key, entry) in failures)
        {
            if (now - entry.Start >= Window)
            {
                failures.TryRemove(key, out _);
            }
        }

        foreach (var (key, until) in lockedUntil)
        {
            if (until <= now)
            {
                lockedUntil.TryRemove(key, out _);
            }
        }
    }

    private int Add(string key, DateTimeOffset now) =>
        failures.AddOrUpdate(
            key,
            _ => (now, 1),
            (_, current) => now - current.Start >= Window ? (now, 1) : (current.Start, current.Count + 1)).Count;

    private bool Reached(string key, int limit) =>
        failures.TryGetValue(key, out var entry)
        && time.GetUtcNow() - entry.Start < Window
        && entry.Count >= limit;

    private static string AddressKey(HttpContext context) => "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown");

    private static string EmailKey(string email) => "email:" + email.Trim().ToUpperInvariant();

    private static string PairKey(HttpContext context, string email) => $"pair:{AddressKey(context)}|{EmailKey(email)}";
}
