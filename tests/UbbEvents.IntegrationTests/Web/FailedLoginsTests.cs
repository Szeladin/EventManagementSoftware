using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Time.Testing;
using System.Net;
using UbbEvents.Web.Security.BotProtection;

namespace UbbEvents.IntegrationTests.Web;

public sealed class FailedLoginsTests
{
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2027, 5, 20, 8, 0, 0, TimeSpan.Zero));

    private static DefaultHttpContext From(string ip) =>
        new() { Connection = { RemoteIpAddress = IPAddress.Parse(ip) } };

    [Fact]
    public void TenthFailureFromOneAddressRequiresCaptcha()
    {
        var failures = new FailedLogins(time);
        var attacker = From("10.0.0.1");

        for (var i = 1; i < FailedLogins.CaptchaAfterFailures; i++)
        {
            failures.Record(attacker, $"u{i}@test.local");
        }

        Assert.False(failures.RequireCaptcha(attacker));
        failures.Record(attacker, "u0@test.local");
        Assert.True(failures.RequireCaptcha(attacker));
        Assert.False(failures.RequireCaptcha(From("10.0.0.2")));
    }

    [Fact]
    public void ThirdFailureForOneEmailRequiresCaptchaFromAnyAddress()
    {
        var failures = new FailedLogins(time);
        for (var i = 1; i < FailedLogins.CaptchaAfterFailuresPerEmail; i++)
        {
            failures.Record(From($"10.0.1.{i}"), "Ktos@Test.local ");
        }

        Assert.False(failures.RequireCaptcha(From("10.0.2.1"), "ktos@test.local"));
        failures.Record(From("10.0.1.9"), "ktos@test.local");

        Assert.True(failures.RequireCaptcha(From("10.0.2.1"), " KTOS@test.local"));
        Assert.False(failures.RequireCaptcha(From("10.0.2.1"), "inny@test.local"));
        Assert.False(failures.RequireCaptcha(From("10.0.2.1")));
    }

    [Fact]
    public void HumanVerificationCountsFailuresOfTheCurrentRequest()
    {
        var failures = new FailedLogins(time);
        var accessor = new HttpContextAccessor { HttpContext = From("10.0.0.1") };
        var human = new HumanVerification(accessor, failures, new BotProtectionService(null!));

        for (var i = 0; i < FailedLogins.CaptchaAfterFailuresPerEmail; i++)
        {
            Assert.False(human.Required("ktos@test.local"));
            human.RecordFailure("ktos@test.local");
        }

        Assert.True(human.Required("ktos@test.local"));
    }

    [Fact]
    public void FifthFailureLocksOnlyThisAddressAndEmailForThreeMinutes()
    {
        var failures = new FailedLogins(time);
        var attacker = From("10.0.0.1");
        for (var i = 1; i < 5; i++)
        {
            failures.Record(attacker, "ktos@test.local");
        }

        Assert.False(failures.LockedOut(attacker, "ktos@test.local"));
        failures.Record(attacker, "KTOS@test.local");

        Assert.True(failures.LockedOut(attacker, " ktos@test.local"));
        Assert.False(failures.LockedOut(From("10.0.0.2"), "ktos@test.local"));
        Assert.False(failures.LockedOut(attacker, "inny@test.local"));

        time.Advance(TimeSpan.FromMinutes(3));
        Assert.False(failures.LockedOut(attacker, "ktos@test.local"));
        failures.Record(attacker, "ktos@test.local");
        Assert.False(failures.LockedOut(attacker, "ktos@test.local"));
    }

    [Fact]
    public void SuccessClearsFailuresOfThisAddressAndEmail()
    {
        var accessor = new HttpContextAccessor { HttpContext = From("10.0.0.1") };
        var human = new HumanVerification(accessor, new FailedLogins(time, 2, 1), new BotProtectionService(null!));

        human.RecordFailure("ktos@test.local");
        human.RecordSuccess("ktos@test.local");
        human.RecordFailure("ktos@test.local");
        Assert.False(human.LockedOut("ktos@test.local"));

        human.RecordFailure("ktos@test.local");
        Assert.True(human.LockedOut("ktos@test.local"));
    }

    [Fact]
    public void CounterStartsAgainAfterTenMinutes()
    {
        var failures = new FailedLogins(time);
        var attacker = From("10.0.0.1");
        for (var i = 0; i < FailedLogins.CaptchaAfterFailures; i++)
        {
            failures.Record(attacker, "ktos@test.local");
        }

        time.Advance(TimeSpan.FromMinutes(10));

        Assert.False(failures.RequireCaptcha(attacker, "ktos@test.local"));
        failures.Record(attacker, "ktos@test.local");
        Assert.False(failures.RequireCaptcha(attacker, "ktos@test.local"));
    }
}