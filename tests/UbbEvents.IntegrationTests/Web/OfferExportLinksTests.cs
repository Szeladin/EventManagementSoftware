using UbbEvents.Application.Offers;
using UbbEvents.Web.Exports;

namespace UbbEvents.IntegrationTests.Web;

public sealed class OfferExportLinksTests
{
    [Fact]
    public void LinksCarryTheMainEvent()
    {
        var filter = new OfferReviewFilter(EditionId: 1, MainEventId: 5, UnitId: 7);

        Assert.EndsWith("?edition=1&event=5&unit=7", ExportEndpoints.OffersHref(filter), StringComparison.Ordinal);
        Assert.EndsWith("?edition=1&event=5&unit=7", ExportEndpoints.EquipmentHref(filter), StringComparison.Ordinal);
    }
}
