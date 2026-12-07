using UbbEvents.Application.Notifications;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Schedule;

namespace UbbEvents.IntegrationTests.Database;

public sealed class TestEmailComposer : IEmailComposer
{
    public Task<EmailMessage> ComposeAsync(EmailRequest request, CancellationToken ct = default)
    {
        var subject = string.Join(" | ", [request.Kind, .. (request.Values ?? []).Select(v => v.ToString())]);
        return Task.FromResult(new EmailMessage(request.Recipient.Email, null, subject, request.Url ?? "", request.Url ?? ""));
    }
}
public sealed class TestReservationLinks : IReservationLinks
{
    public string MyReservations() => "https://test/reservations";
}

public sealed class TestOfferLinks : IOfferLinks
{
    public string MyOffers() => "https://test/offers";

    public string Offer(int id) => $"https://test/offers/{id}";
}