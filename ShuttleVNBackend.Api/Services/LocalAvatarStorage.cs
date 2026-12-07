using ShuttleVNBackend.Application.Interfaces.Users;

namespace ShuttleVNBackend.Api.Services;

internal sealed class LocalAvatarStorage(string directory, ILogger<LocalAvatarStorage> logger) : IAvatarStorage
{
    public const string RequestPath = "/api/uploads/avatars";

    public async Task<string> SaveAsync(Stream content, string extension, CancellationToken ct)
    {
        var name = $"{Guid.NewGuid():N}{extension}";
        var destination = Path.Combine(directory, name);
        var temporaryFile = destination + ".tmp";

        try
        {
            await using (var stream = new FileStream(temporaryFile, FileMode.CreateNew, FileAccess.Write,
                             FileShare.None, bufferSize: 81920, useAsync: true))
            {
                await content.CopyToAsync(stream, ct);
            }

            File.Move(temporaryFile, destination);
            return $"{RequestPath}/{name}";
        }
        finally
        {
            DeleteFile(temporaryFile);
        }
    }

    public void TryDelete(string? url)
    {
        if (url is null || !url.StartsWith(RequestPath + "/", StringComparison.Ordinal))
        {
            return;
        }

        var name = url[(RequestPath.Length + 1)..];
        if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(name), "N", out _) ||
            name != Path.GetFileName(name) || Path.GetExtension(name) is not (".jpg" or ".png" or ".webp"))
        {
            return;
        }

        DeleteFile(Path.Combine(directory, name));
    }

    private void DeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not remove avatar file {FileName}", Path.GetFileName(path));
        }
    }
}
