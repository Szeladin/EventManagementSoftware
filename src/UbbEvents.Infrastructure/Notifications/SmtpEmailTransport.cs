using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using UbbEvents.Application.Notifications;

namespace UbbEvents.Infrastructure.Notifications;

public sealed class SmtpEmailTransport(IOptions<EmailOptions> options) : IEmailTransport
{
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(options.Value.Host) && !string.IsNullOrWhiteSpace(options.Value.FromAddress);

    public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        var o = options.Value;

        using var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(o.FromName, o.FromAddress));
        mime.To.Add(new MailboxAddress(message.ToName ?? string.Empty, message.To));
        mime.Subject = message.Subject;
        mime.Body = new BodyBuilder { HtmlBody = message.HtmlBody, TextBody = message.TextBody }.ToMessageBody();

        using var client = new SmtpClient { Timeout = o.ConnectTimeoutSeconds * 1000 };

        try
        {
            await client.ConnectAsync(o.Host, o.Port, Enum.Parse<SecureSocketOptions>(o.Security, ignoreCase: true), ct);
            if (!string.IsNullOrEmpty(o.UserName))
            {
                await client.AuthenticateAsync(o.UserName, o.Password ?? string.Empty, ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new EmailServerUnavailableException(ex.Message, ex);
        }

        try
        {
            await client.SendAsync(mime, ct);
        }
        catch (Exception ex) when (ex is SmtpProtocolException or SmtpCommandException { StatusCode: < (SmtpStatusCode)500 })
        {
            throw new EmailServerUnavailableException(ex.Message, ex);
        }

        try
        {
            await client.DisconnectAsync(quit: true, ct);
        }
        catch (Exception ex) when (ex is IOException or SmtpProtocolException or SmtpCommandException)
        {
        }
    }

    public static bool IsValidSecurity(string? value) =>
        Enum.TryParse<SecureSocketOptions>(value, ignoreCase: true, out _);
}