using UbbEvents.Domain.Offers;
using UbbEvents.Web.Formatting;

namespace UbbEvents.IntegrationTests.Web;

public sealed class LeaderTextTests
{
    [Fact]
    public void ReplacementAddressOfDeletedLeaderIsHidden()
    {
        var hidden = OfferLeader.AnonymizedEmailPrefix + 39 + OfferLeader.AnonymizedEmailDomain;

        Assert.Equal("anna@example.com", LeaderText.Email("anna@example.com"));
        Assert.Null(LeaderText.Email(hidden));
        Assert.Null(LeaderText.Email(null));
        Assert.Equal("Anna Nowak (anna@example.com)", LeaderText.Describe(new OfferLeaderData(null, "Anna", "Nowak", "anna@example.com")));
        Assert.Equal("Dane usunięte", LeaderText.Describe(new OfferLeaderData(1, "Dane", "usunięte", hidden)));
    }
}
