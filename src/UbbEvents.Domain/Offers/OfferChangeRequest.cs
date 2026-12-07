using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Offers;

public enum OfferChangeStatus
{
    Pending = 0,
    Accepted = 1,
    Rejected = 2,
    Withdrawn = 3,
}

public sealed class OfferChangeRequest
{
    private OfferChangeRequest()
    {
    }

    public int Id { get; private set; }
    public int OfferId { get; private set; }
    public string? RequestedById { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public OfferChangeStatus Status { get; private set; }
    public OfferChange Proposed { get; private set; } = default!;
    public string? DecidedById { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public string? DecisionNote { get; private set; }

    public bool IsPending => Status == OfferChangeStatus.Pending;

    public static OfferChangeRequest Create(int offerId, string userId, OfferChange proposed, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        return new OfferChangeRequest
        {
            OfferId = offerId,
            RequestedById = userId,
            CreatedAt = now,
            UpdatedAt = now,
            Status = OfferChangeStatus.Pending,
            Proposed = proposed,
        };
    }

    public void Replace(OfferChange proposed, DateTimeOffset now)
    {
        EnsurePending();
        Proposed = proposed;
        UpdatedAt = now;
    }

    public void Withdraw(DateTimeOffset now)
    {
        EnsurePending();
        Status = OfferChangeStatus.Withdrawn;
        UpdatedAt = now;
    }

    public void Decide(bool accept, string? note, string userId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        EnsurePending();
        var justification = Text.Optional(note, Offer.NoteMaxLength);
        Status = accept ? OfferChangeStatus.Accepted : OfferChangeStatus.Rejected;
        DecidedById = userId;
        DecidedAt = now;
        DecisionNote = justification;
        UpdatedAt = now;
    }

    public bool AnonymizeLeaders(Func<string, bool> emailMatches)
    {
        var proposed = Proposed;
        var changed = false;
        var leaders = proposed.Leaders
            .Select((leader, index) =>
            {
                if (OfferLeader.IsAnonymizedEmail(leader.Email) || !emailMatches(leader.Email))
                {
                    return leader;
                }

                changed = true;
                return leader with
                {
                    FirstName = OfferLeader.AnonymizedFirstName,
                    LastName = OfferLeader.AnonymizedLastName,
                    Email = $"{OfferLeader.AnonymizedEmailPrefix}p{Id}-{index}{OfferLeader.AnonymizedEmailDomain}",
                };
            })
            .ToList();

        if (changed)
        {
            Proposed = proposed with { Leaders = leaders };
        }

        return changed;
    }

    private void EnsurePending()
    {
        if (!IsPending)
        {
            throw new DomainException(DomainErrors.ChangeNotPending);
        }
    }
}