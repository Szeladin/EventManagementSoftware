using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Privacy;

public sealed class PrivacyClauseVersion
{
    public const int ContentMaxLength = 20000;

    private PrivacyClauseVersion()
    {
    }

    public int Id { get; private set; }
    public int VersionNo { get; private set; }
    public string ContentPl { get; private set; } = string.Empty;
    public string? ContentEn { get; private set; }
    public DateOnly ValidFrom { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string? CreatedById { get; private set; }

    public bool HasPlaceholders => ContainsPlaceholder(ContentPl) || ContainsPlaceholder(ContentEn);

    public static bool ContainsPlaceholder(string? content) => content?.Contains('[', StringComparison.Ordinal) == true;

    public bool IsInForce(DateOnly today) => ValidFrom <= today;

    public static PrivacyClauseVersion Create(
        int versionNo, string? contentPl, string? contentEn, DateOnly validFrom, DateOnly today, string? userId,
        DateTimeOffset now)
    {
        var polish = Text.Required(contentPl, ContentMaxLength);
        var english = Text.Optional(contentEn, ContentMaxLength);
        if (validFrom < today)
        {
            throw new DomainException(DomainErrors.ClauseDateInPast);
        }

        return new PrivacyClauseVersion
        {
            VersionNo = versionNo,
            ContentPl = polish,
            ContentEn = english,
            ValidFrom = validFrom,
            CreatedAt = now,
            CreatedById = userId,
        };
    }

    public static PrivacyClauseVersion? Current(IEnumerable<PrivacyClauseVersion> versions, DateOnly today) =>
        versions
            .Where(v => v.IsInForce(today))
            .OrderByDescending(v => v.ValidFrom).ThenByDescending(v => v.VersionNo)
            .FirstOrDefault();
}
