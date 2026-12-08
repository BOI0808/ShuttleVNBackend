using ShuttleVNBackend.Application.Common;
using ShuttleVNBackend.Application.DTOs.Email;
using ShuttleVNBackend.Application.Exceptions;
using ShuttleVNBackend.Application.Interfaces;
using ShuttleVNBackend.Application.Interfaces.Repositories;
using ShuttleVNBackend.Application.Interfaces.Repositories.Users;
using ShuttleVNBackend.Application.UseCases.Authentication.Services;
using ShuttleVNBackend.Core.Entities.Users;
using ShuttleVNBackend.Core.Entities.Users.Enums;

namespace ShuttleVNBackend.Application.Tests.UseCases.Authentication;

public class AppAuthServiceTests
{
    [Fact]
    public async Task IssueCodeAsync_WithinCooldown_ThrowsConflictException()
    {
        var active = new VerificationCode
        {
            Email = "guest@example.com",
            Type = CodeType.QuickBooking,
            CodeHash = "old-hash",
            IsUsed = false,
            ExpiresAt = DateTime.UtcNow.AddMinutes(4).AddSeconds(30)
        };
        var emailService = new FakeEmailService();
        var service = new AppAuthService(
            new FakeAccountRepository(),
            new FakeVerificationCodeRepository(active),
            new FakeUnitOfWork(),
            emailService);

        await Assert.ThrowsAsync<ConflictException>(() =>
            service.IssueCodeAsync("guest@example.com", CodeType.QuickBooking));
        Assert.Empty(emailService.SentMessages);
    }

    [Fact]
    public async Task IssueCodeAsync_AfterCooldown_ReplacesCodeAndSendsEmail()
    {
        var active = new VerificationCode
        {
            Email = "guest@example.com",
            Type = CodeType.QuickBooking,
            CodeHash = "old-hash",
            IsUsed = false,
            ExpiresAt = DateTime.UtcNow.AddMinutes(3).AddSeconds(30)
        };
        var repo = new FakeVerificationCodeRepository(active);
        var uow = new FakeUnitOfWork();
        var emailService = new FakeEmailService();
        var service = new AppAuthService(
            new FakeAccountRepository(),
            repo,
            uow,
            emailService);

        await service.IssueCodeAsync("guest@example.com", CodeType.QuickBooking);

        Assert.True(repo.DeleteExistingCalled);
        Assert.Single(uow.Added);
        Assert.Single(emailService.SentMessages);
    }

    private sealed class FakeAccountRepository : IAccountRepository
    {
        public Task<PagedResult<UserAccount>> GetAllAsync(PageRequest page, CancellationToken ct = default) =>
            throw new NotImplementedException();

        public Task<UserAccount?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            throw new NotImplementedException();

        public Task<UserAccount?> GetByIdForUpdateAsync(Guid id, CancellationToken ct = default) =>
            throw new NotImplementedException();

        public Task<UserAccount?> GetByEmailAsync(string email, CancellationToken ct = default) =>
            Task.FromResult<UserAccount?>(null);
    }

    private sealed class FakeVerificationCodeRepository(VerificationCode? active) : IVerificationCodeRepository
    {
        public bool DeleteExistingCalled { get; private set; }

        public Task<VerificationCode?> GetActiveAsync(string email, CodeType type, CancellationToken ct = default) =>
            Task.FromResult(active);

        public Task<VerificationCode?> GetAsync(string email, CodeType type, CancellationToken ct = default) =>
            Task.FromResult(active);

        public Task<bool> TryConsumeAsync(string email, CodeType type, string codeHash, DateTime nowUtc, CancellationToken ct = default) =>
            Task.FromResult(false);

        public Task DeleteExistingAsync(string email, CodeType type)
        {
            DeleteExistingCalled = true;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public List<object> Added { get; } = [];

        public Task AddAsync<T>(T entity, CancellationToken ct = default) where T : class
        {
            Added.Add(entity);
            return Task.CompletedTask;
        }

        public void Remove<T>(T entity) where T : class { }
        public void RemoveRange<T>(IEnumerable<T> entities) where T : class { }
        public Task<int> SaveChangesAsync(CancellationToken ct = default) => Task.FromResult(1);
        public Task<int> SaveSystemChangesAsync(CancellationToken ct = default) => Task.FromResult(1);
        public Task LockCourtAsync(int courtId, CancellationToken ct = default) => Task.CompletedTask;
        public Task LockBookingAsync(Guid bookingId, CancellationToken ct = default) => Task.CompletedTask;

        public Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken ct = default) =>
            action(ct);
    }

    private sealed class FakeEmailService : IEmailService
    {
        public List<EmailMessage> SentMessages { get; } = [];

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
        {
            SentMessages.Add(message);
            return Task.CompletedTask;
        }
    }
}

