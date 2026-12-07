using UbbEvents.Application.Common;
using UbbEvents.Application.Images;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Images;

namespace UbbEvents.Application.Editions;

[RequiresPermission(Permissions.ManageEditions)]
public sealed class SetMainEventImage(IUnitOfWorkFactory units, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(int editionId, int mainEventId, Guid? imageId, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<SetMainEventImage>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Editions.FindAsync(editionId, ct) is not { } edition
            || edition.MainEvents.FirstOrDefault(m => m.Id == mainEventId) is not { } mainEvent)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        var image = await ImageAttachment.UseAsync(work, imageId, mainEvent.ImageId, ImageOwner.MainEvent, userId, ct);
        return image.Succeeded ? await work.ApplyAsync(() => edition.SetMainEventImage(mainEventId, imageId), ct) : image;
    }
}