using UbbEvents.Application.Common;
using UbbEvents.Application.Images;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Images;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Offers;

[SignedIn]
public sealed class ReviseOffer(IUnitOfWorkFactory units, AccessGuard guard, TimeProvider time)
{
    public async Task<Result<OfferRevisionOutcome>> ExecuteAsync(OfferInput input, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<ReviseOffer>(ct);

        await using var work = await units.BeginAsync(ct);
        if (input.Id is not int id || await work.Offers.FindMineAsync(id, userId, ct) is not { } offer)
        {
            return Result.Fail<OfferRevisionOutcome>(AppErrors.NotFound);
        }

        if (!work.Offers.TrySetVersion(offer, input.RowVersion))
        {
            return Result.Fail<OfferRevisionOutcome>(AppErrors.Concurrency);
        }

        var edition = (await work.Editions.FindByMainEventAsync(offer.MainEventId, ct))!;
        if (edition.MainEvents.First(m => m.Id == offer.MainEventId).EndDate < time.Today())
        {
            return Result.Fail<OfferRevisionOutcome>(AppErrors.OfferEventEnded);
        }

        var pending = await work.Offers.FindPendingChangeAsync(offer.Id, ct);
        var content = input.Content;
        var type = offer.ActivityTypeId is int typeId
            ? await work.Dictionaries.FindAsync(DictionaryKind.ActivityType, typeId, ct) as ActivityType
            : null;
        if (type is null || !await OfferForm.OptionsAvailableAsync(work, offer, content, input.Equipment, type, edition, ct))
        {
            return Result.Fail<OfferRevisionOutcome>(AppErrors.OptionUnavailable);
        }
        var image = content.ImageId == pending?.Proposed.ImageId
            ? Result.Success
            : await ImageAttachment.UseAsync(work, content.ImageId, offer.ImageId, ImageOwner.Offer, userId, ct);
        if (!image.Succeeded)
        {
            return Result.Fail<OfferRevisionOutcome>(image.Error!);
        }
        var now = time.GetUtcNow();
        var revised = Result.Try(() =>
        {
            var revision = offer.Revise(content, type, input.Leaders, input.Equipment, pending?.Proposed, userId, now);
            switch (revision.Outcome)
            {
                case OfferRevisionOutcome.ChangeRequested:
                    work.Offers.AddChange(OfferChangeRequest.Create(offer.Id, userId, revision.Proposed!, now));
                    break;
                case OfferRevisionOutcome.ChangeUpdated:
                    pending!.Replace(revision.Proposed!, now);
                    break;
                case OfferRevisionOutcome.ChangeWithdrawn:
                    pending!.Withdraw(now);
                    break;
            }

            return revision.Outcome;
        });
        if (!revised.Succeeded || revised.Value == OfferRevisionOutcome.NoChanges)
        {
            return revised;
        }

        var saved = await work.SaveAsync(ct);
        return saved.Succeeded ? revised : Result.Fail<OfferRevisionOutcome>(saved.Error!);
    }
}