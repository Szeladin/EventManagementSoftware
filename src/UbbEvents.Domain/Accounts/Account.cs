using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Accounts;

public sealed class Account
{
    public const int NameMaxLength = 100;

    private Account()
    {
    }

    public string Id { get; private set; } = string.Empty;
    public string FirstName { get; private set; } = string.Empty;
    public string LastName { get; private set; } = string.Empty;
    public Language Language { get; private set; }
    public bool IsBlocked { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? LastLoginAt { get; private set; }
    public DateTimeOffset? InactivityWarnedAt { get; private set; }

    public static Account Register(string id, string firstName, string lastName, Language language, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        var account = new Account { Id = id, CreatedAt = now };
        account.Rename(firstName, lastName);
        account.ChangeLanguage(language);
        return account;
    }

    public void Rename(string firstName, string lastName)
    {
        var first = Text.Required(firstName, NameMaxLength);
        var last = Text.Required(lastName, NameMaxLength);
        FirstName = first;
        LastName = last;
    }

    public void ChangeLanguage(Language language)
    {
        if (!Enum.IsDefined(language))
        {
            throw new ArgumentOutOfRangeException(nameof(language));
        }

        Language = language;
    }

    public void Block(string actorId, bool isAdmin, bool anotherActiveAdminExists)
    {
        if (actorId == Id)
        {
            throw new DomainException(DomainErrors.CannotBlockSelf);
        }

        if (isAdmin && !anotherActiveAdminExists)
        {
            throw new DomainException(DomainErrors.LastAdministrator);
        }

        IsBlocked = true;
    }

    public void Unblock() => IsBlocked = false;

    public void RecordSignIn(DateTimeOffset at)
    {
        LastLoginAt = at;
        InactivityWarnedAt = null;
    }

    public void WarnInactivity(DateTimeOffset at) => InactivityWarnedAt = at;
}