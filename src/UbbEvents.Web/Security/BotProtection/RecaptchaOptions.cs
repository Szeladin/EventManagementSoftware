namespace UbbEvents.Web.Security.BotProtection;

public sealed class RecaptchaOptions
{
    public const string SectionName = "Recaptcha";

    public bool Enabled { get; set; } = true;
    public string SiteKey { get; set; } = string.Empty;
    public string SecretKey { get; set; } = string.Empty;
}