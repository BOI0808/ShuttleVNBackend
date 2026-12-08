using SkiaSharp;
using ShuttleVNBackend.Application.Exceptions;
using ShuttleVNBackend.Application.Interfaces.Repositories;
using ShuttleVNBackend.Application.Interfaces.Repositories.Users;
using ShuttleVNBackend.Application.Interfaces.Users;
using ShuttleVNBackend.Core.Entities.Users.Enums;

namespace ShuttleVNBackend.Application.UseCases.Users.Services;

public sealed class AvatarService(
    IAccountRepository accountRepository,
    IUnitOfWork unitOfWork,
    IAvatarStorage storage,
    TimeProvider clock)
{
    public const int MaxSize = 2 * 1024 * 1024;
    private const long MaxPixels = 24_000_000;

    public async Task<string> UploadAsync(Guid accountId, Stream content, string fileName, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var extension = ValidateImage(content, fileName);
        content.Position = 0;
        var url = await storage.SaveAsync(content, extension, ct);
        await ReplaceAsync(accountId, url, ct);
        return url;
    }

    public Task DeleteAsync(Guid accountId, CancellationToken ct) => ReplaceAsync(accountId, null, ct);

    private async Task ReplaceAsync(Guid accountId, string? url, CancellationToken ct)
    {
        string? previousUrl;
        var saved = false;
        try
        {
            previousUrl = await unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                var account = await accountRepository.GetByIdForUpdateAsync(accountId, token)
                              ?? throw new NotFoundException("Account not found");
                if (account.Status != AccountStatus.Active)
                {
                    throw new ForbiddenException("Account is not active");
                }

                var previous = account.AvatarUrl;
                if (previous != url)
                {
                    account.AvatarUrl = url;
                    account.UpdatedAt = clock.GetUtcNow().UtcDateTime;
                    await unitOfWork.SaveChangesAsync(token);
                    saved = true;
                }

                return previous;
            }, ct);
        }
        catch
        {
            // A failed commit can leave its outcome unknown. Keep the file if the write reached that point.
            if (!saved)
            {
                storage.TryDelete(url);
            }

            throw;
        }

        storage.TryDelete(previousUrl);
    }

    private static string ValidateImage(Stream content, string fileName)
    {
        if (content.Length == 0 || content.Length > MaxSize)
        {
            throw new ValidationException("Avatar must be between 1 byte and 2 MB.");
        }

        var (format, extension) = Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => (SKEncodedImageFormat.Jpeg, ".jpg"),
            ".png" => (SKEncodedImageFormat.Png, ".png"),
            ".webp" => (SKEncodedImageFormat.Webp, ".webp"),
            _ => throw InvalidImage()
        };

        using var codec = SKCodec.Create(new SKManagedStream(content, false));
        if (codec is null || codec.EncodedFormat != format)
        {
            throw InvalidImage();
        }

        var dimensions = codec.Info;
        if ((long)dimensions.Width * dimensions.Height > MaxPixels)
        {
            throw new ValidationException("Avatar must not exceed 24 megapixels.");
        }

        var output = new SKImageInfo(dimensions.Width, dimensions.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var bitmap = new SKBitmap(output);
        if (codec.GetPixels(output, bitmap.GetPixels()) != SKCodecResult.Success)
        {
            throw InvalidImage();
        }

        return extension;
    }

    private static ValidationException InvalidImage() =>
        new("Choose a valid JPG, JPEG, PNG or WebP image.");
}
