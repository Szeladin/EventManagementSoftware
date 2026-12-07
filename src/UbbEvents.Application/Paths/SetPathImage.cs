using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Images;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Schedule;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Images;

namespace UbbEvents.Application.Paths;

[RequiresPermission(Permissions.PlanSchedule)]
public sealed class SetPathImage(IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(int pathId, Guid? imageId, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<SetPathImage>(ct))!;
        var access = await PlanAccess.LoadAsync(units, roles, actor, ct);

        await using var work = await units.BeginAsync(ct);
        if (await PathTarget.FindAsync(work, access, pathId, ct) is not { } path)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        var image = await ImageAttachment.UseAsync(work, imageId, path.ImageId, ImageOwner.Path, actor.UserId, ct);
        return image.Succeeded ? await work.ApplyAsync(() => path.SetImage(imageId), ct) : image;
    }
}