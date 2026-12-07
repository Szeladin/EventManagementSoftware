using System.Security.Claims;
using UbbEvents.Web.Formatting;

namespace UbbEvents.IntegrationTests.Web;

public sealed class AccountNameTests
{
    private static ClaimsPrincipal User(params Claim[] claims) => new(new ClaimsIdentity(claims, "test"));

    [Fact]
    public void NameComesFromTheAccountAndFallsBackToTheAddress()
    {
        var named = User(new Claim(ClaimTypes.Name, "ewa@example.com"), new Claim(ClaimTypes.GivenName, "Ewa"), new Claim(ClaimTypes.Surname, "Nowak-Kowalska"));
        var unnamed = User(new Claim(ClaimTypes.Name, "ewa@example.com"));

        Assert.Equal("Ewa Nowak-Kowalska", AccountName.Of(named));
        Assert.Equal("ewa@example.com", AccountName.Of(unnamed));
        Assert.Null(AccountName.Of(new ClaimsPrincipal()));
    }

    [Fact]
    public void InitialsComeFromTheFirstAndLastWord()
    {
        Assert.Equal("EN", AccountName.Initials("Ewa Nowak-Kowalska"));
        Assert.Equal("AW", AccountName.Initials("Anna Maria Wiśniewska"));
        Assert.Equal("EW", AccountName.Initials("ewa@example.com"));
        Assert.Equal("X", AccountName.Initials("x"));
        Assert.Equal("?", AccountName.Initials(" "));
        Assert.Equal("?", AccountName.Initials(null));
    }
}
