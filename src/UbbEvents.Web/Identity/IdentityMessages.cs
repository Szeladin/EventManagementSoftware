using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;

namespace UbbEvents.Web.Identity;

public sealed class IdentityMessages(IStringLocalizer<AccountResource> localizer, IOptions<IdentityOptions> options)
{
    public string Describe(AccountResult result, string? email = null) =>
        string.Join(" ", result.Errors.Distinct().Select(code => Describe(code, email ?? "")));

    private string Describe(string code, string email) => code switch
    {
        nameof(IdentityErrorDescriber.PasswordTooShort) => localizer[$"IdentityError.{code}", options.Value.Password.RequiredLength],
        nameof(IdentityErrorDescriber.PasswordRequiresUniqueChars) =>
            localizer[$"IdentityError.{code}", options.Value.Password.RequiredUniqueChars],
        AppErrors.EmailTaken => localizer["IdentityError.DuplicateEmail", email],
        nameof(IdentityErrorDescriber.InvalidEmail) or nameof(IdentityErrorDescriber.InvalidUserName) =>
            localizer["IdentityError.InvalidEmail", email],
        _ => localizer[$"IdentityError.{code}"] is { ResourceNotFound: false } text ? text : localizer["IdentityError.DefaultError"],
    };
}
