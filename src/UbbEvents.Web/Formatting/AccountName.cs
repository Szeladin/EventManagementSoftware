using System.Security.Claims;

namespace UbbEvents.Web.Formatting;

public static class AccountName
{
    public static string? Of(ClaimsPrincipal user)
    {
        var name = $"{user.FindFirstValue(ClaimTypes.GivenName)} {user.FindFirstValue(ClaimTypes.Surname)}".Trim();
        return name.Length > 0 ? name : user.Identity?.Name;
    }

    public static string Initials(string? name)
    {
        var parts = name?.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
        return parts.Length switch
        {
            0 => "?",
            1 => parts[0][..Math.Min(2, parts[0].Length)].ToUpperInvariant(),
            _ => $"{parts[0][0]}{parts[^1][0]}".ToUpperInvariant(),
        };
    }
}
