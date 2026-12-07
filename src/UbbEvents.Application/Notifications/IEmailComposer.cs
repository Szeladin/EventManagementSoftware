namespace UbbEvents.Application.Notifications;

public sealed record TermLine(DateOnly Date, TimeOnly StartTime, TimeOnly EndTime, string Place, bool IsCancelled);

public sealed record EmailReservationTerm(
    string Title, string? TitleEn, DateOnly Date, TimeOnly StartTime, TimeOnly EndTime, string Place, int Places,
    TermLine? Previous = null, string? Detail = null);

public sealed record EmailRequest(
    EmailRecipient Recipient, string Kind, string? Url = null, string? Code = null, object[]? Values = null, string? Quote = null,
    IReadOnlyList<TermLine>? Terms = null, EmailReservationTerm? Reservation = null);

public interface IEmailComposer
{
    Task<EmailMessage> ComposeAsync(EmailRequest request, CancellationToken ct = default);
}