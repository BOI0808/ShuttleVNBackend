using Microsoft.EntityFrameworkCore;
using ShuttleVNBackend.Application.Common;
using ShuttleVNBackend.Application.Interfaces.Repositories.Users;
using ShuttleVNBackend.Core.Entities.Users;

namespace ShuttleVNBackend.Infrastructure.Persistence.Repositories.Users;

public class AccountRepository(ShuttleVnDbContext dbContext) : IAccountRepository
{
    public async Task<PagedResult<UserAccount>> GetAllAsync(PageRequest page, CancellationToken ct = default)
    {
        var query = dbContext.UserAccounts.OrderBy(x => x.CreatedAt);
        var totalCount = await query.CountAsync(ct);
        var items = await query
            .Skip((page.PageNumber - 1) * page.PageSize)
            .Take(page.PageSize)
            .ToListAsync(ct);

        return new PagedResult<UserAccount>
        {
            Items = items,
            PageNumber = page.PageNumber,
            PageSize = page.PageSize,
            TotalCount = totalCount
        };
    }

    public async Task<UserAccount?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await dbContext.UserAccounts
            .Include(a => a.Customer)
            .Include(a => a.Employee)
            .FirstOrDefaultAsync(x => x.AccountId == id, ct);
    }

    public async Task<UserAccount?> GetByIdForUpdateAsync(Guid id, CancellationToken ct = default)
    {
        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Account row locks require an active transaction.");
        }

        return await dbContext.UserAccounts
            .FromSql($"""SELECT * FROM "UserAccounts" WHERE "AccountId" = {id} FOR UPDATE""")
            .SingleOrDefaultAsync(ct);
    }

    public async Task<UserAccount?> GetByEmailAsync(string email, CancellationToken ct = default)
    {
        return await dbContext.UserAccounts
            .Include(a => a.Customer)
            .Include(a => a.Employee)
            .Where(u => u.LoginEmail == email)
            .FirstOrDefaultAsync(ct);
    }
}
