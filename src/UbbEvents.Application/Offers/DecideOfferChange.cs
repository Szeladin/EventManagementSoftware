using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Schedule;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Offers;

[RequiresPermission(Permissions.DecideOffers)]
public sealed class DecideOfferChange(
    IUnitOfWorkFactory units,
    IRoleAccessProvider roles,
    IAccountIdentity identity,
    IEmailComposer composer,
    IOfferLinks links,
    OfferTermsUpdater terms,
    AccessGuard guard,
    TimeProvider time)
{
    public async Task<OfferChangeDecision> ExecuteAsync(ChangeDecisionInput input, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<DecideOfferChange>(ct))!;
        var access = await ReviewAccess.LoadAsync(units, roles, actor, ct);

        IReadOnlyList<ChangeBlock> blocks = [];
        var result = await units.SerializableAsync(async work =>
        {
            if (await ReviewTarget.FindAsync(work, access, input.OfferId, ct) is not { } target)
            {
                return Result.Fail(AppErrors.NotFound);
            }

            var (offer, edition) = target;
            if (!access.CanDecide(offer.MainEventId))
            {
                return Result.Fail(AppErrors.OutsideScope);
            }

            if (edition.MainEvents.First(m => m.Id == offer.MainEventId).EndDate < time.Today())
            {
                return Result.Fail(AppErrors.OfferEventEnded);
            }

            if (await work.Offers.FindPendingChangeAsync(offer.Id, ct) is not { } pending)
            {
                return Result.Fail(DomainErrors.ChangeNotPending);
            }

            if (!work.Offers.TrySetVersion(offer, input.RowVersion))
            {
                return Result.Fail(AppErrors.Concurrency);
            }

            var now = time.GetUtcNow();
            IReadOnlyList<string> fields = [];
            var decided = Result.Try(() =>
            {
                if (input.Accept)
                {
                    fields = offer.ApplyChange(pending.Proposed, input.Note, actor.UserId, now, access.ReviewsOwn);
                }
                else
                {
                    offer.RejectChange(input.Note, actor.UserId, now, access.ReviewsOwn);
                }

                pending.Decide(input.Accept, input.Note, actor.UserId, now);
            });
            if (!decided.Succeeded)
            {
                return decided;
            }

            blocks = await terms.ApplyAsync(work, offer, fields, now, ct);
            if (blocks.Count > 0)
            {
                return Result.Fail(AppErrors.ChangeBlocked);
            }

            if (offer.AuthorId == actor.UserId)
            {
                return Available(await work.SaveAsync(ct));
            }

            var message = await AuthorEmail.ComposeAsync(
                identity, composer, offer.AuthorId, input.Accept ? EmailKinds.OfferChangeAccepted : EmailKinds.OfferChangeRejected,
                links.Offer(offer.Id), [offer.Title], pending.DecisionNote, ct);
            if (message is not null)
            {
                work.Emails.Enqueue(message, now);
            }

            return Available(await work.SaveAsync(ct));
        }, ct);

        return result.Succeeded ? OfferChangeDecision.Success : new OfferChangeDecision(result.Error, blocks);
    }

    private static Result Available(Result saved) => saved.Error == AppErrors.InUse ? Result.Fail(AppErrors.ProposedOptionDeleted) : saved;
}
