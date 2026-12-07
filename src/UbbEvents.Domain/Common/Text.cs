namespace UbbEvents.Domain.Common;

internal static class Text
{
    public static string Required(string? value, int maxLength)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            throw new DomainException(DomainErrors.NameRequired);
        }

        return Limited(text, maxLength);
    }

    public static string? Optional(string? value, int maxLength)
    {
        var text = value?.Trim();
        return string.IsNullOrEmpty(text) ? null : Limited(text, maxLength);
    }

    private static string Limited(string text, int maxLength) =>
        text.Length <= maxLength ? text : throw new DomainException(DomainErrors.TextTooLong);
}