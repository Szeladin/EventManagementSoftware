using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Notifications;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.Infrastructure.Security;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Notifications;

[Collection(DatabaseCollection.Name)]
public sealed class EmailQueueTests(DatabaseFixture fixture) : IAsyncLifetime
{
    private static readonly EmailBatchSettings Settings = new(BatchSize: 20, MaxAttempts: 3, DelayBetweenMessages: TimeSpan.Zero);
    private static readonly DateTimeOffset Start = new(2027, 5, 20, 8, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider time = new(Start);
    private readonly FakeEmailTransport transport = new();

    private IDbContextFactory<AppDbContext> Factory => fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>();

    private IUnitOfWorkFactory Units => fixture.Services.GetRequiredService<IUnitOfWorkFactory>();

    public async Task InitializeAsync()
    {
        if (LocalDb.IsAvailable)
        {
            await using var db = await Factory.CreateDbContextAsync();
            await db.OutgoingEmails.ExecuteDeleteAsync();
        }
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static EmailMessage Message(string to) => new(to, "Anna Nowak", "Temat", "<p>Treść</p>", "Treść");

    private async Task QueueAsync(string to)
    {
        await using var work = await Units.BeginAsync();
        work.Emails.Enqueue(Message(to), time.GetUtcNow());
        await work.SaveAsync();
    }

    private AccessGuard Guard => new(new CurrentActor(), fixture.Services.GetRequiredService<IRoleAccessProvider>());

    private async Task<EmailBatchResult> SendAsync(EmailBatchSettings? settings = null)
    {
        using var system = TestActors.AsSystem();
        return (await new SendEmailBatch(Units, transport, time, Guard).ExecuteAsync(settings ?? Settings)).Result;
    }

    private async Task<List<OutgoingEmail>> QueueContentAsync()
    {
        await using var db = await Factory.CreateDbContextAsync();
        return await db.OutgoingEmails.AsNoTracking().OrderBy(e => e.Id).ToListAsync();
    }

    [LocalDbFact]
    public async Task QueuedEmailWaitsForSending()
    {
        await QueueAsync("anna@test.local");

        var email = Assert.Single(await QueueContentAsync());
        Assert.Equal(("anna@test.local", EmailStatus.Pending, 0, Start), (email.To, email.Status, email.Attempts, email.NextAttemptAt));
        Assert.Empty(transport.Sent);
    }

    [LocalDbFact]
    public async Task PendingEmailsAreSentInOrder()
    {
        await QueueAsync("first@test.local");
        await QueueAsync("second@test.local");

        Assert.Equal(EmailBatchResult.Worked, await SendAsync());

        Assert.Equal(["first@test.local", "second@test.local"], transport.Sent.Select(m => m.To));
        Assert.All(await QueueContentAsync(), e => Assert.Equal((EmailStatus.Sent, Start), (e.Status, e.SentAt)));
        Assert.Equal(EmailBatchResult.Idle, await SendAsync());
    }

    [LocalDbFact]
    public async Task FailedEmailIsRetriedLaterAndFinallyMarkedFailed()
    {
        transport.Failure = () => new InvalidOperationException("550 Mailbox unavailable");
        await QueueAsync("missing@test.local");

        await SendAsync();
        var email = Assert.Single(await QueueContentAsync());
        Assert.Equal((EmailStatus.Pending, 1, Start.AddMinutes(1)), (email.Status, email.Attempts, email.NextAttemptAt));

        Assert.Equal(EmailBatchResult.Idle, await SendAsync());

        time.Advance(TimeSpan.FromMinutes(1));
        await SendAsync();
        time.Advance(TimeSpan.FromMinutes(5));
        await SendAsync();

        email = Assert.Single(await QueueContentAsync());
        Assert.Equal((EmailStatus.Failed, 3, "550 Mailbox unavailable"), (email.Status, email.Attempts, email.LastError));
        Assert.Equal(3, transport.Calls);
    }

    [LocalDbFact]
    public async Task UnavailableServerStopsBatchWithoutUsingAttempts()
    {
        transport.Failure = () => new EmailServerUnavailableException("Connection refused", new IOException());
        await QueueAsync("first@test.local");
        await QueueAsync("second@test.local");

        Assert.Equal(EmailBatchResult.ServerUnavailable, await SendAsync());

        Assert.Equal(1, transport.Calls);
        Assert.All(await QueueContentAsync(), e => Assert.Equal((EmailStatus.Pending, 0), (e.Status, e.Attempts)));
    }

    [LocalDbFact]
    public async Task EmailDeletedWhileSendingDoesNotStopTheRestFromBeingMarkedSent()
    {
        await QueueAsync("first@test.local");
        await QueueAsync("deleted@test.local");
        await QueueAsync("third@test.local");
        transport.Sending = async message =>
        {
            if (message.To == "deleted@test.local")
            {
                await using var db = await Factory.CreateDbContextAsync();
                await db.OutgoingEmails.Where(e => e.To == message.To).ExecuteDeleteAsync();
            }
        };

        Assert.Equal(EmailBatchResult.Worked, await SendAsync());

        var left = await QueueContentAsync();
        Assert.Equal(["first@test.local", "third@test.local"], left.Select(e => e.To));
        Assert.All(left, e => Assert.Equal(EmailStatus.Sent, e.Status));
        Assert.Equal(EmailBatchResult.Idle, await SendAsync());
        Assert.Equal(3, transport.Calls);
    }

    [LocalDbFact]
    public async Task CleanupRemovesOnlyOldSentAndFailedEmails()
    {
        var oldSent = OutgoingEmail.Create("old-sent@test.local", null, "Temat", "", "", Start.AddDays(-8));
        oldSent.MarkSent(Start.AddDays(-8));
        var recentSent = OutgoingEmail.Create("recent-sent@test.local", null, "Temat", "", "", Start.AddDays(-1));
        recentSent.MarkSent(Start.AddDays(-1));
        var oldFailed = OutgoingEmail.Create("old-failed@test.local", null, "Temat", "", "", Start.AddDays(-31));
        oldFailed.MarkAttemptFailed("550", Start.AddDays(-31), maxAttempts: 1);
        var recentFailed = OutgoingEmail.Create("recent-failed@test.local", null, "Temat", "", "", Start.AddDays(-2));
        recentFailed.MarkAttemptFailed("550", Start.AddDays(-2), maxAttempts: 1);
        var oldPending = OutgoingEmail.Create("old-pending@test.local", null, "Temat", "", "", Start.AddDays(-40));
        await using (var db = await Factory.CreateDbContextAsync())
        {
            db.OutgoingEmails.AddRange(oldSent, recentSent, oldFailed, recentFailed, oldPending);
            await db.SaveChangesAsync();
        }

        using var system = TestActors.AsSystem();
        var removed = await new CleanupEmails(Units, time, Guard).ExecuteAsync(keepSentDays: 7, keepFailedDays: 30);

        Assert.Equal(2, removed);
        Assert.Equal(
            ["recent-sent@test.local", "recent-failed@test.local", "old-pending@test.local"],
            (await QueueContentAsync()).Select(e => e.To));
    }
}