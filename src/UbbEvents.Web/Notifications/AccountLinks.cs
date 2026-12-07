using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using UbbEvents.Application.Accounts;

namespace UbbEvents.Web.Notifications;

public sealed class AccountLinks(AppLinks links) : IAccountLinks
{
    public string ResetPassword(string userId, string token) =>
        To("Account/ResetPassword", ("userId", userId), ("code", Encode(token)));

    public string ForgotPassword() => To("Account/ForgotPassword");

    public string ConfirmEmail(string userId, string token, string? returnUrl = null) =>
        To("Account/ConfirmEmail", ("userId", userId), ("code", Encode(token)), ("returnUrl", returnUrl));

    public string ConfirmEmailChange(string userId, string newEmail, string token) =>
        To("Account/ConfirmEmailChange", ("userId", userId), ("email", newEmail), ("code", Encode(token)));

    public string SignIn() => To("Account/Login");

    public string Panel() => To("admin");

    private string To(string path, params (string Name, string? Value)[] query) =>
        links.To(QueryHelpers.AddQueryString(path, query.Where(q => q.Value is not null).Select(q => KeyValuePair.Create(q.Name, q.Value))));

    private static string Encode(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
}