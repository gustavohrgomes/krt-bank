using KrtBank.Accounts.Domain.Accounts;

namespace KrtBank.Accounts.Application.Accounts;

/// <summary>Opens an Account for a Holder. The CPF may come with or without mask.</summary>
public sealed record OpenAccount(string HolderName, string Cpf);

public static class OpenAccountHandler
{
    /// <remarks>
    /// The duplicate check is the friendly path; a concurrent Opening with the same CPF is caught
    /// by the unique index and translated to the same error by Infrastructure.
    /// The Account keeps its domain events so the transaction can turn them into integration events.
    /// </remarks>
    public static async Task<AccountDetails> Handle(
        OpenAccount command,
        IAccountRepository accounts,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var holderName = HolderName.Create(command.HolderName);
        var cpf = Cpf.Create(command.Cpf);

        if (await accounts.ExistsByCpfAsync(cpf, cancellationToken))
        {
            throw AccountUseCaseErrors.CpfAlreadyRegistered();
        }

        var account = Account.Open(holderName, cpf, clock.GetUtcNow());
        accounts.Add(account);

        return AccountDetails.From(account);
    }
}
