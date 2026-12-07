using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Images;

public sealed class StoredImage
{
    public const int ReasonMaxLength = 500;

    private StoredImage()
    {
    }

    public Guid Id { get; private set; }
    public ImageOwner Owner { get; private set; }
    public string UploadedById { get; private set; } = string.Empty;
    public DateTimeOffset UploadedAt { get; private set; }
    public int Width { get; private set; }
    public int Height { get; private set; }
    public long SizeBytes { get; private set; }
    public ImageSizes Sizes { get; private set; }
    public bool RightsConfirmed { get; private set; }
    public ImageStatus Status { get; private set; }
    public string? RemovedById { get; private set; }
    public string? RemovedReason { get; private set; }
    public DateTimeOffset? RemovedAt { get; private set; }

    public static StoredImage Create(
        Guid id, ImageOwner owner, string userId, bool rightsConfirmed, int width, int height, long sizeBytes,
        ImageSizes sizes, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        if (!rightsConfirmed)
        {
            throw new DomainException(DomainErrors.ImageRightsRequired);
        }

        return new StoredImage
        {
            Id = id,
            Owner = owner,
            UploadedById = userId,
            UploadedAt = now,
            Width = width,
            Height = height,
            SizeBytes = sizeBytes,
            Sizes = sizes,
            RightsConfirmed = true,
            Status = ImageStatus.Uploaded,
        };
    }

    public void EnsureUsableBy(ImageOwner owner, string userId)
    {
        var usable = Status != ImageStatus.Removed && Owner == owner && UploadedById == userId;
        if (!usable)
        {
            throw new DomainException(DomainErrors.ImageUnavailable);
        }
    }

    public void MarkAttached()
    {
        if (Status == ImageStatus.Uploaded)
        {
            Status = ImageStatus.Attached;
        }
    }

    public void Remove(string userId, string? reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        RemovedReason = Text.Required(reason, ReasonMaxLength);
        RemovedById = userId;
        RemovedAt = now;
        Status = ImageStatus.Removed;
    }
}