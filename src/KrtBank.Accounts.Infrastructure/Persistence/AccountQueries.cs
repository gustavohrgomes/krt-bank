using KrtBank.Accounts.Application.Accounts;
using Microsoft.EntityFrameworkCore;

namespace KrtBank.Accounts.Infrastructure.Persistence;

/// <summary>Public because Wolverine's generated handlers construct it directly.</summary>
public sealed class AccountQueries(AccountsDbContext db) : IAccountQueries
{
    public Task<AccountDetails?> GetByIdAsync(Guid accountId, CancellationToken cancellationToken) =>
        db.Accounts
            .AsNoTracking()
            .Where(a => a.Id == accountId)
            .Select(a => new AccountDetails(
                a.Id,
                a.HolderName.Value,
                a.Cpf.Value,
                a.Status,
                a.CreatedAt,
                a.UpdatedAt,
                a.Version))
            .SingleOrDefaultAsync(cancellationToken);
}
