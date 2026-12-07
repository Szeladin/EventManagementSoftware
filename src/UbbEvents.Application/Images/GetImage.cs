using UbbEvents.Application.Accounts;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Images;

namespace UbbEvents.Application.Images;

[Anonymous]
public sealed class GetImage(IImageQueries queries, IImageFiles files, IRoleAccessProvider roles, AccessGuard guard)
{
    public async Task<ImageFile?> ExecuteAsync(Guid id, int width, CancellationToken ct = default)
    {
        var actor = await guard.EnsureAsync<GetImage>(ct);
        var requested = width switch
        {
            ImageRules.SmallWidth => ImageSizes.Small,
            ImageRules.MediumWidth => ImageSizes.Medium,
            ImageRules.LargeWidth => ImageSizes.Large,
            _ => ImageSizes.None,
        };
        if (requested == ImageSizes.None || await queries.AccessAsync(id, ct) is not { } access)
        {
            return null;
        }

        if (!access.IsPublic && !await CanSeePrivateAsync(actor, access, ct))
        {
            return null;
        }

        var size = ImageRules.Pick(access.Sizes, requested);
        var stream = size == ImageSizes.None ? null : files.Open(id, size);
        return stream is null ? null : new ImageFile(stream, access.IsPublic);
    }

    private async Task<bool> CanSeePrivateAsync(Actor? actor, ImageAccess access, CancellationToken ct) =>
        actor is not null
        && (actor.UserId == access.UploadedById || RoleAccess.HasPanelAccess(await roles.GetAsync(actor.Roles, ct), actor.HasTwoFactor));
}