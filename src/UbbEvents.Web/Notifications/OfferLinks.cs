using UbbEvents.Application.Offers;

namespace UbbEvents.Web.Notifications;

public sealed class OfferLinks(AppLinks links) : IOfferLinks
{
    public string MyOffers() => links.To("offers");

    public string Offer(int id) => links.To($"offers/{id}");
}