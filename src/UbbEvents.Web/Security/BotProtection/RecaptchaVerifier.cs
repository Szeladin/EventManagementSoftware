using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace UbbEvents.Web.Security.BotProtection;

public interface IRecaptchaVerifier
{
    Task<bool> VerifyAsync(string? token, string? remoteIp, CancellationToken ct = default);
}

public sealed partial class RecaptchaVerifier(
    HttpClient http, IOptions<RecaptchaOptions> options, IConfiguration configuration, ILogger<RecaptchaVerifier> logger)
    : IRecaptchaVerifier
{
    private static readonly Uri VerifyUri = new("https://www.google.com/recaptcha/api/siteverify");

    public async Task<bool> VerifyAsync(string? token, string? remoteIp, CancellationToken ct = default)
    {
        var o = options.Value;
        if (!o.Enabled)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(o.SecretKey))
        {
            LogMissingSecret(logger);
            return false;
        }

        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        var form = new Dictionary<string, string> { ["secret"] = o.SecretKey, ["response"] = token };
        if (!string.IsNullOrEmpty(remoteIp))
        {
            form["remoteip"] = remoteIp;
        }

        try
        {
            using var content = new FormUrlEncodedContent(form);
            using var response = await http.PostAsync(VerifyUri, content, ct);
            response.EnsureSuccessStatusCode();

            var result = await response.Content.ReadFromJsonAsync<SiteVerifyResponse>(ct);
            if (result?.Success == true && FromOwnSite(result.Hostname))
            {
                return true;
            }

            var errors = result?.ErrorCodes ?? [];
            LogRejected(logger, errors);
            return false;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            LogVerifyError(logger, ex);
            return false;
        }
    }

    private bool FromOwnSite(string? hostname) =>
        !Uri.TryCreate(configuration["App:PublicUrl"], UriKind.Absolute, out var site)
        || string.Equals(site.Host, hostname, StringComparison.OrdinalIgnoreCase);

    private sealed record SiteVerifyResponse(
        [property: JsonPropertyName("success")] bool Success,
        [property: JsonPropertyName("hostname")] string? Hostname,
        [property: JsonPropertyName("error-codes")] string[]? ErrorCodes);

    [LoggerMessage(Level = LogLevel.Error, Message = "Brak Recaptcha:SecretKey — formularz odrzucony.")]
    private static partial void LogMissingSecret(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "reCAPTCHA odrzucona: {Errors}")]
    private static partial void LogRejected(ILogger logger, string[] errors);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Błąd połączenia z usługą reCAPTCHA.")]
    private static partial void LogVerifyError(ILogger logger, Exception ex);
}