using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Tests.Notifications;

public sealed class EmailUseCaseTests
{
    private static readonly EmailBatchSettings Settings = new(BatchSize: 10, MaxAttempts: 3, DelayBetweenMessages: TimeSpan.Zero);

    private readonly FakeDatabase database = new();
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2030, 5, 20, 8, 0, 0, TimeSpan.Zero));
    private readonly Transport transport = new();

    private sealed class Transport : IEmailTransport
    {
        public List<string> Sent { get; } = [];

        public bool ServerDown { get; set; }

        public bool Rejects { get; set; }

        public bool IsConfigured => true;

        public Task SendAsync(EmailMessage message, CancellationToken ct = default)
        {
            if (ServerDown)
            {
                throw new EmailServerUnavailableException("brak połączenia", new InvalidOperationException());
            }

            if (Rejects)
            {
                throw new InvalidOperationException("adres odrzucony");
            }

            Sent.Add(message.To);
            return Task.CompletedTask;
        }
    }

    private async Task QueueAsync(string to)
    {
        await using var work = await database.BeginAsync();
        work.Emails.Enqueue(new EmailMessage(to, null, "Temat", "<p>Treść</p>", "Treść"), time.GetUtcNow());
        await work.SaveAsync();
    }

    private Task<EmailBatchReport> SendAsync() => new SendEmailBatch(database, transport, time, Access.System).ExecuteAsync(Settings);

    [Fact]
    public async Task BatchSendsDueMessagesAndSavesEach()
    {
        await QueueAsync("a@test.local");
        await QueueAsync("b@test.local");

        var report = await SendAsync();

        Assert.Equal(EmailBatchResult.Worked, report.Result);
        Assert.Equal(2, report.Sent.Count);
        Assert.Empty(report.Failed);
        Assert.Equal(["a@test.local", "b@test.local"], transport.Sent);
        Assert.All(database.Emails.Queued, e => Assert.Equal(EmailStatus.Sent, e.Status));
        Assert.Equal(4, database.Saves);
    }

    [Fact]
    public async Task RejectedMessageIsReportedWithAttemptAndError()
    {
        await QueueAsync("a@test.local");
        transport.Rejects = true;

        var report = await SendAsync();

        var failure = Assert.Single(report.Failed);
        Assert.Equal((1, "adres odrzucony"), (failure.Attempt, failure.Error));
        Assert.Empty(report.Sent);
    }

    [Fact]
    public async Task UnavailableServerStopsBatchWithoutUsingAttempts()
    {
        await QueueAsync("a@test.local");
        transport.ServerDown = true;

        var report = await SendAsync();

        Assert.Equal((EmailBatchResult.ServerUnavailable, "brak połączenia"), (report.Result, report.ServerError));
        var email = Assert.Single(database.Emails.Queued);
        Assert.Equal((EmailStatus.Pending, 0), (email.Status, email.Attempts));
    }

    [Fact]
    public async Task MessageThatCannotBeSavedIsLeftOutOfLaterSaves()
    {
        await QueueAsync("a@test.local");
        await QueueAsync("b@test.local");
        database.ConflictingSaves = 1;

        var report = await SendAsync();

        Assert.Equal(2, report.Sent.Count);
        Assert.Equal(["a@test.local"], database.Emails.Forgotten.Select(e => e.To));
    }

    [Fact]
    public async Task EmptyQueueIsIdle()
    {
        Assert.Equal(EmailBatchResult.Idle, (await SendAsync()).Result);
    }
}
