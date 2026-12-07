using UbbEvents.Domain.Notifications;

namespace UbbEvents.Domain.Tests.Notifications;

public class OutgoingEmailTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 12, 0, 0, TimeSpan.Zero);

    private static OutgoingEmail NewEmail() =>
        OutgoingEmail.Create("jan@example.com", "Jan Kowalski", "Temat", "<p>Treść</p>", "Treść", Now);

    [Fact]
    public void CreateSetsPendingAndDueImmediately()
    {
        var email = NewEmail();

        Assert.Equal(EmailStatus.Pending, email.Status);
        Assert.Equal(0, email.Attempts);
        Assert.Equal(Now, email.NextAttemptAt);
    }

    [Fact]
    public void SubjectIsOneLineAndFitsTheColumn()
    {
        var subject = "Oferta \u201e" + new string('a', 400) + "\u201d\r\nwysłana";

        var email = OutgoingEmail.Create("jan@example.com", null, subject, "", "", Now);
        var shortOne = OutgoingEmail.Create("jan@example.com", null, " Temat\nz nową linią ", "", "", Now);

        Assert.Equal(OutgoingEmail.SubjectMaxLength, email.Subject.Length);
        Assert.EndsWith("…", email.Subject, StringComparison.Ordinal);
        Assert.Equal("Temat z nową linią", shortOne.Subject);
    }

    [Fact]
    public void CreateRequiresRecipient()
    {
        Assert.Throws<ArgumentException>(() =>
            OutgoingEmail.Create(" ", null, "Temat", "", "", Now));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 5)]
    [InlineData(3, 15)]
    [InlineData(4, 60)]
    public void FailedAttemptSchedulesRetryWithGrowingDelay(int attempts, int expectedDelayMinutes)
    {
        var email = NewEmail();

        for (var i = 0; i < attempts; i++)
        {
            email.MarkAttemptFailed("SMTP timeout", Now, maxAttempts: 10);
        }

        Assert.Equal(EmailStatus.Pending, email.Status);
        Assert.Equal(Now.AddMinutes(expectedDelayMinutes), email.NextAttemptAt);
        Assert.Equal("SMTP timeout", email.LastError);
    }

    [Fact]
    public void FailedAttemptAfterMaxAttemptsBecomesFailed()
    {
        var email = NewEmail();

        for (var i = 0; i < 5; i++)
        {
            email.MarkAttemptFailed("błąd", Now, maxAttempts: 5);
        }

        Assert.Equal(EmailStatus.Failed, email.Status);
        Assert.Equal(5, email.Attempts);
    }

    [Fact]
    public void FailedAttemptTruncatesLongError()
    {
        var email = NewEmail();

        email.MarkAttemptFailed(new string('x', 5000), Now, maxAttempts: 5);

        Assert.Equal(OutgoingEmail.MaxErrorLength, email.LastError!.Length);
    }

    [Fact]
    public void ServerUnavailableKeepsEmailDueWithoutUsingAttempt()
    {
        var email = NewEmail();

        email.NoteServerUnavailable("Connection refused");

        Assert.Equal(EmailStatus.Pending, email.Status);
        Assert.Equal(0, email.Attempts);
        Assert.Equal(Now, email.NextAttemptAt);
        Assert.Equal("Connection refused", email.LastError);
    }

    [Fact]
    public void MarkSentSetsSentAtAndClearsError()
    {
        var email = NewEmail();
        email.MarkAttemptFailed("błąd", Now, maxAttempts: 5);

        email.MarkSent(Now.AddMinutes(2));

        Assert.Equal(EmailStatus.Sent, email.Status);
        Assert.Equal(Now.AddMinutes(2), email.SentAt);
        Assert.Null(email.LastError);
    }
}
