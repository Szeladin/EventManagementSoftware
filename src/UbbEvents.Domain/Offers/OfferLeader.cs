using System.Linq.Expressions;
using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Offers;

public sealed class OfferLeader
{
    public const int NameMaxLength = 100;
    public const int EmailMaxLength = 256;
    public const string AnonymizedFirstName = "Dane";
    public const string AnonymizedLastName = "usunięte";
    public const string AnonymizedEmailPrefix = "usunieto-";
    public const string AnonymizedEmailDomain = "@anonim.invalid";

    private OfferLeader()
    {
    }

    internal OfferLeader(OfferLeaderData data)
    {
        Change(data);
    }

    public int Id { get; private set; }
    public int OfferId { get; private set; }
    public string FirstName { get; private set; } = string.Empty;
    public string LastName { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;

    public static Expression<Func<OfferLeader, string>> AnonymizedEmail { get; } =
        leader => AnonymizedEmailPrefix + leader.Id + AnonymizedEmailDomain;

    public static bool IsAnonymizedEmail(string email) => email.EndsWith(AnonymizedEmailDomain, StringComparison.Ordinal);

    internal bool Change(OfferLeaderData data)
    {
        var firstName = Text.Required(data.FirstName, NameMaxLength);
        var lastName = Text.Required(data.LastName, NameMaxLength);
        var email = Text.Required(data.Email, EmailMaxLength);
        if (!IsEmail(email))
        {
            throw new DomainException(DomainErrors.EmailInvalid);
        }

        var changed = firstName != FirstName || lastName != LastName || email != Email;
        FirstName = firstName;
        LastName = lastName;
        Email = email;
        return changed;
    }

    private static bool IsEmail(string value)
    {
        var at = value.IndexOf('@', StringComparison.Ordinal);
        return at > 0 && at == value.LastIndexOf('@') && at < value.Length - 1 && !value.Contains(' ', StringComparison.Ordinal);
    }
}