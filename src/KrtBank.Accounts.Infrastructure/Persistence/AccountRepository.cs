using KrtBank.Accounts.Domain.Accounts;
using Microsoft.EntityFrameworkCore;

namespace KrtBank.Accounts.Infrastructure.Persistence;

/// <summary>Public because Wolverine's generated handlers construct it directly.</summary>
/// <remarks>
/// Never calls <c>SaveChanges</c>: Wolverine's transactional middleware detects the
/// <see cref="AccountsDbContext"/> behind this repository and commits after the handler.
/// </remarks>
public sealed class AccountRepository(AccountsDbContext db) : IAccountRepository
{
    public Task<bool> ExistsByCpfAsync(Cpf cpf, CancellationToken cancellationToken) =>
        db.Accounts.AnyAsync(a => a.Cpf == cpf, cancellationToken);

    public void Add(Account account) => db.Accounts.Add(account);

    public Task<Account?> GetByIdAsync(Guid accountId, CancellationToken cancellationToken) =>
        db.Accounts.FirstOrDefaultAsync(a => a.Id == accountId, cancellationToken);
}
