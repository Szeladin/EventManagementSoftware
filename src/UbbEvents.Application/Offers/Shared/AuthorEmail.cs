using UbbEvents.Application.Accounts;
using UbbEvents.Application.Notifications;

namespace UbbEvents.Application.Offers;

internal static class AuthorEmail
{
    public static Task<EmailMessage?> ComposeAsync(
        IAccountIdentity identity, IEmailComposer composer, string? authorId, string kind, string url, object[] values, string? quote,
        CancellationToken ct) =>
        ComposeAsync(identity, composer, authorId, kind, url, values, quote, null, ct);

    public static async Task<EmailMessage?> ComposeAsync(
        IAccountIdentity identity, IEmailComposer composer, string? authorId, string kind, string url, object[] values, string? quote,
        IReadOnlyList<TermLine>? terms, CancellationToken ct)
    {
        if (authorId is null || await identity.FindAsync(authorId, ct) is not { } author)
        {
            return null;
        }

        var recipient = new EmailRecipient(author.Email, author.FirstName, author.LastName, author.Language);
        return await composer.ComposeAsync(new EmailRequest(recipient, kind, url, Values: values, Quote: quote, Terms: terms), ct);
    }
}