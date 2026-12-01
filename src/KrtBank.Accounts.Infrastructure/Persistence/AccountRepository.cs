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
    /// <remarks>Ignores the Removed-Account query filter: a Removed Account keeps its CPF forever.</remarks>
    public Task<bool> ExistsByCpfAsync(Cpf cpf, CancellationToken cancellationToken) =>
        db.Accounts.IgnoreQueryFilters().AnyAsync(a => a.Cpf == cpf, cancellationToken);

    public void Add(Account account) => db.Accounts.Add(account);

    /// <remarks>The global query filter hides Removed Accounts.</remarks>
    public Task<Account?> GetByIdAsync(Guid accountId, CancellationToken cancellationToken) =>
        db.Accounts.SingleOrDefaultAsync(a => a.Id == accountId, cancellationToken);
}
