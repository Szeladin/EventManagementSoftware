using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using UbbEvents.Application.Accounts;

namespace UbbEvents.Web.Security;

public static class CurrentUser
{
    public static string? UserId(this ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier);

    public static Actor? ToActor(this ClaimsPrincipal user) =>
        user.UserId() is { } id
            ? new Actor(id, [.. user.FindAll(ClaimTypes.Role).Select(c => c.Value)], user.HasClaim("amr", "mfa"))
            : null;

    public static async Task<string> GetIdAsync(this Task<AuthenticationState> state) =>
        (await state).User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new InvalidOperationException("Brak identyfikatora zalogowanego użytkownika.");
}
