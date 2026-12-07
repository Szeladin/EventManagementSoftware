namespace UbbEvents.Domain.Offers;

public sealed class OfferComment
{
    public const int ContentMaxLength = 2000;

    private OfferComment()
    {
    }

    internal OfferComment(string authorId, string content, DateTimeOffset createdAt)
    {
        AuthorId = authorId;
        Content = content;
        CreatedAt = createdAt;
    }

    public long Id { get; private set; }
    public int OfferId { get; private set; }
    public string? AuthorId { get; private set; }
    public string Content { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
}