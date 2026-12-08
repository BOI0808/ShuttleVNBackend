namespace ShuttleVNBackend.Application.Interfaces.Users;

public interface IAvatarStorage
{
    Task<string> SaveAsync(Stream content, string extension, CancellationToken ct);
    void TryDelete(string? url);
}
