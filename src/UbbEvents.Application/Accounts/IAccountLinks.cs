namespace UbbEvents.Application.Accounts;

public interface IAccountLinks
{
    string ResetPassword(string userId, string token);

    string ForgotPassword();

    string ConfirmEmail(string userId, string token, string? returnUrl = null);

    string ConfirmEmailChange(string userId, string newEmail, string token);

    string SignIn();

    string Panel();
}