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
}
