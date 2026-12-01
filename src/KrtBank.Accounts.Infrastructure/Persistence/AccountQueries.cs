using System.Linq.Expressions;
using KrtBank.Accounts.Application.Accounts;
using KrtBank.Accounts.Domain.Accounts;
using Microsoft.EntityFrameworkCore;

namespace KrtBank.Accounts.Infrastructure.Persistence;

/// <summary>Public because Wolverine's generated handlers construct it directly.</summary>
public sealed class AccountQueries(AccountsDbContext db) : IAccountQueries
{
    private static readonly Expression<Func<Account, AccountDetails>> ToDetails = a => new AccountDetails(
        a.Id,
        a.HolderName.Value,
        a.Cpf.Value,
        a.Status,
        a.CreatedAt,
        a.UpdatedAt,
        a.Version);

    public Task<AccountDetails?> GetByIdAsync(Guid accountId, CancellationToken cancellationToken) =>
        db.Accounts
            .AsNoTracking()
            .Where(a => a.Id == accountId)
            .Select(ToDetails)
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
            .Select(ToDetails)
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
