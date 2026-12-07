using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Offers;

[SignedIn]
public sealed class SubmitOffer(
    IUnitOfWorkFactory units,
    IAccountIdentity identity,
    IEmailComposer composer,
    IOfferLinks links,
    AccessGuard guard,
    TimeProvider time)
{
    public async Task<Result<int>> ExecuteAsync(OfferInput input, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<SubmitOffer>(ct);

        await using var work = await units.BeginAsync(ct);
        var applied = await OfferForm.ApplyAsync(work, input, userId, submit: true, time, ct);
        if (!applied.Succeeded)
        {
            return Result.Fail<int>(applied.Error!);
        }

        var (offer, edition) = applied.Value!;
        if (await identity.FindAsync(userId, ct) is { } author)
        {
            var english = author.Language == Language.En;
            var recipient = new EmailRecipient(author.Email, author.FirstName, author.LastName, author.Language);
            var message = await composer.ComposeAsync(
                new EmailRequest(
                    recipient,
                    EmailKinds.OfferSubmitted,
                    links.MyOffers(),
                    Values: [offer.Title, Localized.Pick(edition.NamePl, edition.NameEn, english)]),
                ct);
            work.Emails.Enqueue(message, time.GetUtcNow());
        }

        var saved = await work.SaveAsync(ct);
        return saved.Succeeded ? Result.Ok(offer.Id) : Result.Fail<int>(saved.Error!);
    }
}