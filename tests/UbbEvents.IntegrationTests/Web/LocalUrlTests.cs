using UbbEvents.Web.Security;

namespace UbbEvents.IntegrationTests.Web;

public class LocalUrlTests
{
    [Theory]
    [InlineData("/", "/")]
    [InlineData("/Account/Manage", "/Account/Manage")]
    [InlineData("/program?day=2027-05-20", "/program?day=2027-05-20")]
    public void AddressInsideTheApplicationIsKept(string url, string expected)
    {
        Assert.Equal(expected, LocalUrl.Safe(url));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://evil.example")]
    [InlineData("//evil.example")]
    [InlineData("/\\evil.example")]
    [InlineData("Account/Manage")]
    [InlineData("/\t/evil.example")]
    public void AddressOutsideTheApplicationLeadsHome(string? url)
    {
        Assert.Equal("/", LocalUrl.Safe(url));
    }
}