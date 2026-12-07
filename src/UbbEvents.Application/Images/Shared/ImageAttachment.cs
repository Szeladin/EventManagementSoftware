using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Images;

namespace UbbEvents.Application.Images;

internal static class ImageAttachment
{
    public static async Task<Result> UseAsync(
        IUnitOfWork work, Guid? imageId, Guid? currentId, ImageOwner owner, string userId, CancellationToken ct)
    {
        if (imageId is not Guid id || id == currentId)
        {
            return Result.Success;
        }

        if (await work.Images.FindAsync(id, ct) is not { } image)
        {
            return Result.Fail(DomainErrors.ImageUnavailable);
        }

        return Result.Try(() =>
        {
            image.EnsureUsableBy(owner, userId);
            image.MarkAttached();
        });
    }
}