using UbbEvents.Application.Common;
using UbbEvents.Application.Images;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Images;

namespace UbbEvents.Application.Editions;

[RequiresPermission(Permissions.ManageEditions)]
public sealed class SetEditionImage(IUnitOfWorkFactory units, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(int editionId, Guid? imageId, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<SetEditionImage>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Editions.FindAsync(editionId, ct) is not { } edition)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        var image = await ImageAttachment.UseAsync(work, imageId, edition.ImageId, ImageOwner.Edition, userId, ct);
        return image.Succeeded ? await work.ApplyAsync(() => edition.SetImage(imageId), ct) : image;
    }
}