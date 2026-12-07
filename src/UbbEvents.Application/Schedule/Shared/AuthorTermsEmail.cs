using UbbEvents.Application.Accounts;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Persistence;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Schedule;

public sealed class AuthorTermsEmail(IAccountIdentity identity, IEmailComposer composer, IOfferLinks links)
{
    public async Task QueueAsync(
        IUnitOfWork work, Offer offer, string actorId, bool first, string? note, DateTimeOffset now, CancellationToken ct)
    {
        if (offer.AuthorId is null || offer.AuthorId == actorId)
        {
            return;
        }

        var terms = await work.Slots.TermsAsync(offer.Id, ct);
        var kind = first ? EmailKinds.OfferScheduled : EmailKinds.OfferTermsChanged;
        var quote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        var message = await AuthorEmail.ComposeAsync(
            identity, composer, offer.AuthorId, kind, links.Offer(offer.Id), [offer.Title], quote, terms, ct);
        if (message is not null)
        {
            work.Emails.Enqueue(message, now);
        }
    }
}