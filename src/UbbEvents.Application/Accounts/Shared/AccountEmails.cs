using UbbEvents.Application.Notifications;
using UbbEvents.Application.Persistence;

namespace UbbEvents.Application.Accounts;

public sealed class AccountEmails(IEmailComposer composer, IUnitOfWorkFactory units, TimeProvider time)
{
    public async Task SendAsync(AccountProfile account, string kind, string? url, CancellationToken ct = default) =>
        await SendAsync(account, account.Email, kind, url, ct);

    public async Task SendAsync(AccountProfile account, string to, string kind, string? url, CancellationToken ct = default) =>
        await EnqueueAsync(await ComposeAsync(account, to, kind, url, ct), ct);

    public async Task SendAsync(AccountProfile account, string kind, string? url, object[] values, CancellationToken ct = default)
    {
        var recipient = new EmailRecipient(account.Email, account.FirstName, account.LastName, account.Language);
        await EnqueueAsync(await composer.ComposeAsync(new EmailRequest(recipient, kind, url, Values: values), ct), ct);
    }

    private async Task EnqueueAsync(EmailMessage message, CancellationToken ct)
    {
        await using var work = await units.BeginAsync(ct);
        work.Emails.Enqueue(message, time.GetUtcNow());
        await work.SaveAsync(ct);
    }

    public Task<EmailMessage> ComposeAsync(AccountProfile account, string to, string kind, string? url, CancellationToken ct = default) =>
        composer.ComposeAsync(new EmailRequest(new EmailRecipient(to, account.FirstName, account.LastName, account.Language), kind, url), ct);
}
