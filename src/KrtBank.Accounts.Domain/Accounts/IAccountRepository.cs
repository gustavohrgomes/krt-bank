namespace KrtBank.Accounts.Domain.Accounts;

/// <summary>
/// Write-side persistence of the Account aggregate. Changes are committed by the
/// Application's transaction (Wolverine <c>AutoApplyTransactions</c>), never here.
/// </summary>
public interface IAccountRepository
{
    /// <summary>True when any Account ever used this CPF (Removed ones included).</summary>
    Task<bool> ExistsByCpfAsync(Cpf cpf, CancellationToken cancellationToken);

    void Add(Account account);

    /// <summary>The tracked Account, or null when it does not exist. Changes on it are committed by the transaction.</summary>
    Task<Account?> GetByIdAsync(Guid accountId, CancellationToken cancellationToken);
}
