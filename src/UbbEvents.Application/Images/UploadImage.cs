using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Images;

namespace UbbEvents.Application.Images;

[SignedIn]
public sealed class UploadImage(
    IUnitOfWorkFactory units,
    IImageProcessor processor,
    IImageFiles files,
    ImageUploadSettings settings,
    AccessGuard guard,
    TimeProvider time)
{
    private static readonly SemaphoreSlim Gate = new(2);

    public async Task<Result<UploadedImage>> ExecuteAsync(
        Stream content, ImageOwner owner, bool rightsConfirmed, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<UploadImage>(ct);
        if (!rightsConfirmed)
        {
            return Result.Fail<UploadedImage>(DomainErrors.ImageRightsRequired);
        }

        await using var work = await units.BeginAsync(ct);
        var now = time.GetUtcNow();
        if (settings.UploadsPerHour > 0
            && await work.Images.CountUploadedSinceAsync(userId, now.AddHours(-1), ct) >= settings.UploadsPerHour)
        {
            return Result.Fail<UploadedImage>(AppErrors.ImageUploadLimit);
        }

        if (await ReadLimitedAsync(content, ct) is not { } bytes)
        {
            return Result.Fail<UploadedImage>(AppErrors.ImageTooLarge);
        }

        Result<ProcessedImage> processed;
        await Gate.WaitAsync(ct);
        try
        {
            processed = await Task.Run(() => processor.Process(bytes, owner), ct);
        }
        finally
        {
            Gate.Release();
        }

        if (!processed.Succeeded)
        {
            return Result.Fail<UploadedImage>(processed.Error!);
        }

        var image = processed.Value!;
        var id = Guid.NewGuid();
        await files.SaveAsync(id, image.Variants, ct);
        work.Images.Add(StoredImage.Create(id, owner, userId, rightsConfirmed, image.Width, image.Height, image.Bytes, image.Sizes, now));
        var saved = await work.SaveAsync(ct);
        if (!saved.Succeeded)
        {
            files.Delete(id);
            return Result.Fail<UploadedImage>(saved.Error!);
        }

        return Result.Ok(new UploadedImage(id, image.Width, image.Height));
    }

    private static async Task<byte[]?> ReadLimitedAsync(Stream content, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > ImageRules.MaxBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}