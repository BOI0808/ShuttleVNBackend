using SkiaSharp;
using ShuttleVNBackend.Application.Common;
using ShuttleVNBackend.Application.Exceptions;
using ShuttleVNBackend.Application.Interfaces.Repositories;
using ShuttleVNBackend.Application.Interfaces.Repositories.Users;
using ShuttleVNBackend.Application.Interfaces.Users;
using ShuttleVNBackend.Application.UseCases.Users.Services;
using ShuttleVNBackend.Core.Entities.Users;
using ShuttleVNBackend.Core.Entities.Users.Enums;

namespace ShuttleVNBackend.Application.Tests.UseCases.Users;

public class AvatarServiceTests
{
    [Theory]
    [InlineData("portrait.jpeg", ".jpg")]
    [InlineData("portrait.PNG", ".png")]
    [InlineData("portrait.webp", ".webp")]
    public async Task UploadAsync_ValidImage_ReplacesAvatarAfterCommit(string fileName, string expectedExtension)
    {
        var fixture = new AvatarFixture();
        using var image = CreateImage(expectedExtension);

        var url = await fixture.Service.UploadAsync(fixture.Account.AccountId, image, fileName, default);

        Assert.Equal($"new{expectedExtension}", url);
        Assert.Equal(url, fixture.Account.AvatarUrl);
        Assert.Equal(["write", "save", "commit", "delete:old.png"], fixture.Events);
    }

    [Fact]
    public async Task UploadAsync_RejectsCorruptMismatchedUnsupportedAndOversizeFiles()
    {
        var fixture = new AvatarFixture();
        using var corrupt = new MemoryStream([137, 80, 78, 71, 13, 10, 26, 10]);
        using var png = CreateImage(".png");
        using var oversized = new MemoryStream(new byte[AvatarService.MaxSize + 1]);

        await Assert.ThrowsAsync<ValidationException>(() =>
            fixture.Service.UploadAsync(fixture.Account.AccountId, corrupt, "portrait.png", default));
        await Assert.ThrowsAsync<ValidationException>(() =>
            fixture.Service.UploadAsync(fixture.Account.AccountId, png, "portrait.jpeg", default));
        png.Position = 0;
        await Assert.ThrowsAsync<ValidationException>(() =>
            fixture.Service.UploadAsync(fixture.Account.AccountId, png, "portrait.gif", default));
        await Assert.ThrowsAsync<ValidationException>(() =>
            fixture.Service.UploadAsync(fixture.Account.AccountId, oversized, "portrait.png", default));
        Assert.Empty(fixture.Events);
    }

    [Fact]
    public async Task UploadAsync_WhenDatabaseSaveFails_RemovesOnlyNewFile()
    {
        var fixture = new AvatarFixture { FailSave = true };
        using var image = CreateImage(".png");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            fixture.Service.UploadAsync(fixture.Account.AccountId, image, "portrait.png", default));

        Assert.Equal(["write", "save", "delete:new.png"], fixture.Events);
    }

    [Fact]
    public async Task DeleteAsync_DeletesAfterCommitAndCanBeRetried()
    {
        var fixture = new AvatarFixture();

        await fixture.Service.DeleteAsync(fixture.Account.AccountId, default);
        await fixture.Service.DeleteAsync(fixture.Account.AccountId, default);

        Assert.Null(fixture.Account.AvatarUrl);
        Assert.Equal(["save", "commit", "delete:old.png", "commit"], fixture.Events);
    }

    [Fact]
    public async Task DeleteAsync_DisabledAccount_PreservesExistingAvatar()
    {
        var fixture = new AvatarFixture();
        fixture.Account.Status = AccountStatus.Disabled;

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            fixture.Service.DeleteAsync(fixture.Account.AccountId, default));

        Assert.Equal("old.png", fixture.Account.AvatarUrl);
        Assert.Empty(fixture.Events);
    }

    private static MemoryStream CreateImage(string extension)
    {
        using var image = new SKBitmap(2, 2);
        image.Erase(SKColors.Green);
        var format = extension switch
        {
            ".jpg" => SKEncodedImageFormat.Jpeg,
            ".png" => SKEncodedImageFormat.Png,
            ".webp" => SKEncodedImageFormat.Webp,
            _ => throw new ArgumentOutOfRangeException(nameof(extension))
        };
        using var encoded = image.Encode(format, 100);
        return new MemoryStream(encoded.ToArray());
    }

    private sealed class AvatarFixture : IAccountRepository, IUnitOfWork, IAvatarStorage
    {
        public UserAccount Account { get; } = new()
        {
            AccountId = Guid.NewGuid(),
            AvatarUrl = "old.png",
            Status = AccountStatus.Active
        };

        public List<string> Events { get; } = [];
        public bool FailSave { private get; init; }
        public AvatarService Service => new(this, this, this, TimeProvider.System);

        public Task<UserAccount?> GetByIdForUpdateAsync(Guid id, CancellationToken ct) =>
            Task.FromResult(id == Account.AccountId ? Account : null);

        public Task<int> SaveChangesAsync(CancellationToken ct)
        {
            Events.Add("save");
            if (FailSave)
            {
                throw new InvalidOperationException("Simulated database error");
            }

            return Task.FromResult(1);
        }

        public async Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken ct)
        {
            var result = await action(ct);
            Events.Add("commit");
            return result;
        }

        public Task<string> SaveAsync(Stream content, string extension, CancellationToken ct)
        {
            Assert.Equal(0, content.Position);
            Events.Add("write");
            return Task.FromResult($"new{extension}");
        }

        public void TryDelete(string? url)
        {
            if (url is not null)
            {
                Events.Add($"delete:{url}");
            }
        }

        public Task<PagedResult<UserAccount>> GetAllAsync(PageRequest page, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<UserAccount?> GetByIdAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<UserAccount?> GetByEmailAsync(string email, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync<T>(T entity, CancellationToken ct) where T : class => throw new NotSupportedException();
        public void Remove<T>(T entity) where T : class => throw new NotSupportedException();
        public void RemoveRange<T>(IEnumerable<T> entities) where T : class => throw new NotSupportedException();
        public Task<int> SaveSystemChangesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task LockCourtAsync(int courtId, CancellationToken ct) => throw new NotSupportedException();
        public Task LockBookingAsync(Guid bookingId, CancellationToken ct) => throw new NotSupportedException();
    }
}
