using System.Security.Claims;
using UbbEvents.Web.Identity;

namespace UbbEvents.IntegrationTests.Web;

public class SessionSignInTests
{
    private static ClaimsPrincipal Session(bool twoFactor) =>
        new(new ClaimsIdentity(twoFactor ? [new Claim("amr", "mfa")] : [], "test"));

    [Fact]
    public void TwoFactorMarkStaysOnlyWhileTwoFactorIsEnabled()
    {
        Assert.Single(SessionSignIn.KeptClaims(Session(twoFactor: true), twoFactorEnabled: true));
        Assert.Empty(SessionSignIn.KeptClaims(Session(twoFactor: true), twoFactorEnabled: false));
        Assert.Empty(SessionSignIn.KeptClaims(Session(twoFactor: false), twoFactorEnabled: true));
        Assert.Empty(SessionSignIn.KeptClaims(null, twoFactorEnabled: true));
    }

    [Fact]
    public void OnlyTheOwnSessionIsRefreshed()
    {
        var owner = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u-1")], "test"));
        var guest = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u-1")]));

        Assert.True(SessionSignIn.IsSessionOf(owner, "u-1"));
        Assert.False(SessionSignIn.IsSessionOf(owner, "u-2"));
        Assert.False(SessionSignIn.IsSessionOf(guest, "u-1"));
        Assert.False(SessionSignIn.IsSessionOf(null, "u-1"));
    }
}
