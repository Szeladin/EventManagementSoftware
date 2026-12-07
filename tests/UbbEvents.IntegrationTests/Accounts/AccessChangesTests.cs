using Microsoft.Extensions.Time.Testing;
using UbbEvents.Infrastructure.Accounts;

namespace UbbEvents.IntegrationTests.Accounts;

public sealed class AccessChangesTests
{
    private static readonly DateTimeOffset Start = new(2027, 5, 20, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void SessionFromBeforeRestartIsCheckedOnce()
    {
        var time = new FakeTimeProvider(Start);
        var changes = new AccessChanges(time);

        Assert.True(changes.IsStale("anna", Start.AddHours(-1)));
        Assert.False(changes.IsStale("anna", Start.AddSeconds(2)));
    }

    [Fact]
    public void ChangedUserSessionIsStaleUntilRenewed()
    {
        var time = new FakeTimeProvider(Start);
        var changes = new AccessChanges(time);
        var issued = Start.AddMinutes(1);
        time.Advance(TimeSpan.FromMinutes(5));

        changes.NotifyUser("anna", sessionEnded: false);

        Assert.True(changes.IsStale("anna", issued));
        Assert.False(changes.IsStale("jan", issued));
        Assert.False(changes.IsStale("anna", time.GetUtcNow().AddSeconds(2)));
    }

    [Fact]
    public void ChangeIsForgottenOnceItsSessionsHaveExpired()
    {
        var time = new FakeTimeProvider(Start);
        var changes = new AccessChanges(time);
        var issued = Start.AddMinutes(1);
        time.Advance(TimeSpan.FromMinutes(5));
        changes.NotifyUser("anna", sessionEnded: false);

        time.Advance(AccessChanges.LongestSession);
        changes.NotifyUser("jan", sessionEnded: false);
        Assert.True(changes.IsStale("anna", issued));

        time.Advance(TimeSpan.FromSeconds(2));
        changes.NotifyUser("ewa", sessionEnded: false);
        Assert.False(changes.IsStale("anna", issued));
        Assert.True(changes.IsStale("jan", issued));
    }

    [Fact]
    public void ListenersAreNotified()
    {
        var changes = new AccessChanges(new FakeTimeProvider(Start));
        (string Id, bool Ended)? user = null;
        var rolesChanged = false;
        changes.UserChanged += (id, ended) => user = (id, ended);
        changes.RolesChanged += () => rolesChanged = true;

        changes.NotifyUser("anna", sessionEnded: true);
        changes.NotifyRoles();

        Assert.Equal(("anna", true), user);
        Assert.True(rolesChanged);
    }

    [Fact]
    public void ClosedPageDoesNotStopOtherListeners()
    {
        var changes = new AccessChanges(new FakeTimeProvider(Start));
        var notified = false;
        changes.RolesChanged += () => throw new ObjectDisposedException("page");
        changes.RolesChanged += () => notified = true;

        changes.NotifyRoles();

        Assert.True(notified);
    }
}
