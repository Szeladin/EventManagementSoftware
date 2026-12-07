using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Tests.Accounts;

public class AccountTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

    private static Account Anna() => Account.Register("anna", "Anna", "Nowak", Language.Pl, Now);

    [Fact]
    public void RegisterSetsDataAndTrimsNames()
    {
        var account = Account.Register("anna", "  Anna ", " Nowak  ", Language.En, Now);

        Assert.Equal("anna", account.Id);
        Assert.Equal(("Anna", "Nowak"), (account.FirstName, account.LastName));
        Assert.Equal(Language.En, account.Language);
        Assert.Equal(Now, account.CreatedAt);
        Assert.False(account.IsBlocked);
        Assert.Null(account.LastLoginAt);
        Assert.Null(account.InactivityWarnedAt);
    }

    [Fact]
    public void RegisterRequiresId()
    {
        Assert.Throws<ArgumentException>(() => Account.Register(" ", "Anna", "Nowak", Language.Pl, Now));
    }

    [Theory]
    [InlineData(" ", "Nowak")]
    [InlineData("Anna", "")]
    public void EmptyNameIsRejected(string firstName, string lastName)
    {
        var ex = Assert.Throws<DomainException>(() => Account.Register("anna", firstName, lastName, Language.Pl, Now));

        Assert.Equal(DomainErrors.NameRequired, ex.Code);
    }

    [Fact]
    public void TooLongNameIsRejected()
    {
        var ex = Assert.Throws<DomainException>(() => Anna().Rename("Anna", new string('a', Account.NameMaxLength + 1)));

        Assert.Equal(DomainErrors.TextTooLong, ex.Code);
    }

    [Fact]
    public void RenameKeepsOldNamesWhenSecondIsInvalid()
    {
        var account = Anna();

        Assert.Throws<DomainException>(() => account.Rename("Ewa", " "));

        Assert.Equal(("Anna", "Nowak"), (account.FirstName, account.LastName));
    }

    [Fact]
    public void RenameChangesNames()
    {
        var account = Anna();

        account.Rename(" Ewa ", "Kowalska");

        Assert.Equal(("Ewa", "Kowalska"), (account.FirstName, account.LastName));
    }

    [Fact]
    public void ChangeLanguageSetsLanguage()
    {
        var account = Anna();

        account.ChangeLanguage(Language.En);

        Assert.Equal(Language.En, account.Language);
    }

    [Fact]
    public void UnknownLanguageIsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Anna().ChangeLanguage((Language)7));
    }

    [Fact]
    public void BlockingOwnAccountIsRejected()
    {
        var account = Anna();

        var ex = Assert.Throws<DomainException>(() => account.Block("anna", isAdmin: true, anotherActiveAdminExists: true));

        Assert.Equal(DomainErrors.CannotBlockSelf, ex.Code);
        Assert.False(account.IsBlocked);
    }

    [Fact]
    public void BlockingLastAdministratorIsRejected()
    {
        var account = Anna();

        var ex = Assert.Throws<DomainException>(() => account.Block("admin", isAdmin: true, anotherActiveAdminExists: false));

        Assert.Equal(DomainErrors.LastAdministrator, ex.Code);
        Assert.False(account.IsBlocked);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void BlockAndUnblockChangeState(bool isAdmin, bool anotherActiveAdminExists)
    {
        var account = Anna();

        account.Block("admin", isAdmin, anotherActiveAdminExists);
        Assert.True(account.IsBlocked);

        account.Unblock();
        Assert.False(account.IsBlocked);
    }

    [Fact]
    public void SignInRecordsTimeAndClearsInactivityWarning()
    {
        var account = Anna();
        TestSetter.Property(account, nameof(Account.InactivityWarnedAt), Now);

        account.RecordSignIn(Now.AddDays(1));

        Assert.Equal(Now.AddDays(1), account.LastLoginAt);
        Assert.Null(account.InactivityWarnedAt);
    }

    [Fact]
    public void InactivityWarningRemembersItsTime()
    {
        var account = Anna();

        account.WarnInactivity(Now);

        Assert.Equal(Now, account.InactivityWarnedAt);
    }
}