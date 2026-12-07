using UbbEvents.Application.Common;
using UbbEvents.Application.Privacy;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Privacy;

namespace UbbEvents.Application.Accounts;

public sealed record RegistrationInput(string FirstName, string LastName, string Email, string Password, Language Language, string? ReturnUrl = null);

[Anonymous]
public sealed class RegisterAccount(
    IAccountIdentity identity,
    IPrivacyClauses clauses,
    IAccountLinks links,
    AccountEmails emails,
    TimeProvider time)
{
    public async Task<AccountResult> ExecuteAsync(RegistrationInput input, CancellationToken ct = default)
    {
        var created = Result.Try(() =>
            Account.Register(Guid.NewGuid().ToString(), input.FirstName, input.LastName, input.Language, time.GetUtcNow()));
        if (!created.Succeeded)
        {
            return AccountResult.Fail(created.Error!);
        }

        var account = created.Value!;
        var email = input.Email.Trim();
        var consent = PrivacyClauseVersion.Current(await clauses.ListVersionsAsync(ct), time.Today()) is { } clause
            ? Consent.ForRegistration(account.Id, clause.Id, time.GetUtcNow())
            : null;

        var profile = new AccountProfile(account.Id, email, account.FirstName, account.LastName, account.Language, EmailConfirmed: false);
        var registered = await identity.RegisterAsync(
            account, email, input.Password, BuiltInRoles.User, consent,
            token => emails.ComposeAsync(
                profile, email, EmailKinds.Confirm, links.ConfirmEmail(account.Id, token, input.ReturnUrl), ct),
            ct);
        return registered.Errors.All(e => e == AppErrors.EmailTaken) ? AccountResult.Success : registered;
    }
}