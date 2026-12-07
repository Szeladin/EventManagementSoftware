using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Tests.Accounts;

public sealed class InactiveAccountsTests
{
    private static readonly DateTimeOffset Now = new(2030, 5, 20, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeDatabase database = new();
    private readonly FakeIdentity identity = new();
    private readonly FakeCandidates candidates = new();
    private readonly CapturingComposer composer = new();
    private readonly FakeTimeProvider time = new(Now);

    private Task<InactiveAccountsResult> RunAsync() =>
        new ProcessInactiveAccounts(candidates, identity, composer, new FakeLinks(), database, time, Access.System).ExecuteAsync();

    [Fact]
    public async Task OverdueAccountsAreDeletedAndNewOnesWarnedWithDeletionDate()
    {
        database.Settings.Current.Update(7, 1, 12, 30);
        identity.Add("old");
        identity.Add("idle");
        database.Accounts.Add("idle");
        candidates.Delete = ["old"];
        candidates.Warn = ["idle", "missing"];

        var result = await RunAsync();

        Assert.Equal((1, 1), (result.Deleted, result.Warned));
        Assert.Empty(result.Failures);
        Assert.Equal(["old"], identity.Deleted);
        Assert.Equal((Now.AddDays(-30), Now.AddMonths(-12)), (candidates.WarnedBefore, candidates.InactiveBefore));
        Assert.Equal(new DateOnly(2030, 5, 20), candidates.Today);
        Assert.Equal(Now, database.Accounts.Stored["idle"].InactivityWarnedAt);
        var request = Assert.Single(composer.Requests);
        Assert.Equal((EmailKinds.AccountInactive, "idle@test.local", "https://test/login"), (request.Kind, request.Recipient.Email, request.Url));
        Assert.Equal([new DateOnly(2030, 6, 19)], request.Values!);
        Assert.Single(database.Emails.Queued);
    }

    [Fact]
    public async Task FailureOfOneAccountDoesNotStopTheOthers()
    {
        identity.FailingDeletes.Add("bad");
        identity.Add("broken");
        identity.Add("idle");
        database.Accounts.Add("broken");
        database.Accounts.Add("idle");
        composer.FailingFor.Add("broken@test.local");
        candidates.Delete = ["bad", "old"];
        candidates.Warn = ["broken", "idle"];

        var result = await RunAsync();

        Assert.Equal((1, 1), (result.Deleted, result.Warned));
        Assert.Equal(["bad", "broken"], result.Failures.Select(f => f.UserId));
        Assert.Equal(["old"], identity.Deleted);
        Assert.Null(database.Accounts.Stored["broken"].InactivityWarnedAt);
        Assert.Equal(Now, database.Accounts.Stored["idle"].InactivityWarnedAt);
    }

    [Fact]
    public async Task AccountActiveAgainIsNotDeleted()
    {
        candidates.Delete = ["back", "old"];
        candidates.NoLonger.Add("back");

        var result = await RunAsync();

        Assert.Equal(1, result.Deleted);
        Assert.Equal(["old"], identity.Deleted);
    }

    [Fact]
    public async Task CancellationIsNotTreatedAsAccountFailure()
    {
        using var source = new CancellationTokenSource();
        candidates.Delete = ["old"];
        candidates.BeforeCheck = source.Cancel;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new ProcessInactiveAccounts(candidates, identity, composer, new FakeLinks(), database, time, Access.System).ExecuteAsync(source.Token));
    }

    private sealed class FakeCandidates : IInactiveAccounts
    {
        public IReadOnlyList<string> Warn { get; set; } = [];

        public IReadOnlyList<string> Delete { get; set; } = [];

        public DateTimeOffset? InactiveBefore { get; private set; }

        public DateTimeOffset? WarnedBefore { get; private set; }

        public DateOnly? Today { get; private set; }

        public HashSet<string> NoLonger { get; } = [];

        public Action? BeforeCheck { get; set; }

        public Task<bool> MayDeleteAsync(string userId, DateTimeOffset warnedBefore, DateOnly today, CancellationToken ct = default)
        {
            BeforeCheck?.Invoke();
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(warnedBefore == WarnedBefore && today == Today && !NoLonger.Contains(userId));
        }

        public Task<IReadOnlyList<string>> ToWarnAsync(DateTimeOffset inactiveBefore, DateOnly today, int limit, CancellationToken ct = default)
        {
            InactiveBefore = inactiveBefore;
            return Task.FromResult(Warn);
        }

        public Task<IReadOnlyList<string>> ToDeleteAsync(DateTimeOffset warnedBefore, DateOnly today, int limit, CancellationToken ct = default)
        {
            (WarnedBefore, Today) = (warnedBefore, today);
            return Task.FromResult(Delete);
        }
    }

    private sealed class CapturingComposer : IEmailComposer
    {
        public List<EmailRequest> Requests { get; } = [];

        public HashSet<string> FailingFor { get; } = [];

        public Task<EmailMessage> ComposeAsync(EmailRequest request, CancellationToken ct = default)
        {
            if (FailingFor.Contains(request.Recipient.Email))
            {
                throw new InvalidOperationException(request.Recipient.Email);
            }

            Requests.Add(request);
            return Task.FromResult(new EmailMessage(request.Recipient.Email, null, request.Kind, "", ""));
        }
    }
}