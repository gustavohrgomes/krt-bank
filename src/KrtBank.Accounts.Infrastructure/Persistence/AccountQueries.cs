using KrtBank.Accounts.Application.Accounts;
using KrtBank.Accounts.Domain.Accounts;
using Microsoft.EntityFrameworkCore;

namespace KrtBank.Accounts.Infrastructure.Persistence;

/// <summary>Public because Wolverine's generated handlers construct it directly.</summary>
public sealed class AccountQueries(AccountsDbContext db) : IAccountQueries
{
    public Task<AccountDetails?> GetByIdAsync(Guid accountId, CancellationToken cancellationToken) =>
        db.Accounts
            .AsNoTracking()
            .Where(a => a.Id == accountId)
            .Select(AccountDetails.Projection)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<AccountPage> ListAsync(
        AccountListFilter filter, int page, int pageSize, CancellationToken cancellationToken)
    {
        var matches = Filter(db.Accounts.AsNoTracking(), filter);

        var totalCount = await matches.CountAsync(cancellationToken);
        var items = await matches
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(AccountDetails.Projection)
            .ToListAsync(cancellationToken);

        return new AccountPage(items, page, pageSize, totalCount);
    }

    /// <summary>Each filter is one optional <c>Where</c>; add new ones here.</summary>
    private static IQueryable<Account> Filter(IQueryable<Account> accounts, AccountListFilter filter)
    {
        if (filter.Status is { } status)
        {
            accounts = accounts.Where(a => a.Status == status);
        }

        if (filter.Cpf is { } cpf)
        {
            accounts = accounts.Where(a => a.Cpf == cpf);
        }

        return accounts;
    }
}
