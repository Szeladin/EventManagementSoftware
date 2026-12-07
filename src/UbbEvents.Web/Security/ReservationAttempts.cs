using System.Threading.RateLimiting;

namespace UbbEvents.Web.Security;

public sealed class ReservationAttempts : IDisposable
{
    public const int DefaultPerMinute = 10;
    public const string TooManyAttempts = "TooManyAttempts";

    private readonly PartitionedRateLimiter<string> limiter;

    public ReservationAttempts(IConfiguration configuration)
    {
        var perMinute = Math.Max(1, configuration.GetValue("RateLimiting:ReservationsPerUserPerMinute", DefaultPerMinute));
        limiter = PartitionedRateLimiter.Create<string, string>(userId => RateLimitPartition.GetFixedWindowLimiter(
            userId, _ => new FixedWindowRateLimiterOptions { PermitLimit = perMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    }

    public bool TryAttempt(string userId)
    {
        using var lease = limiter.AttemptAcquire(userId);
        return lease.IsAcquired;
    }

    public void Dispose() => limiter.Dispose();
}