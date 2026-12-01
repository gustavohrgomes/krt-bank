using KrtBank.Accounts.Contracts;
using KrtBank.Accounts.Domain.Accounts;

namespace KrtBank.Accounts.Application.Accounts;

/// <summary>Opens an Account for a Holder. The CPF may come with or without mask.</summary>
public sealed record OpenAccount(string HolderName, string Cpf);

public static class OpenAccountHandler
{
    /// <remarks>
    /// The duplicate check is the friendly path; a concurrent Opening with the same CPF is caught
    /// by the unique index and translated to the same error by Infrastructure.
    /// The integration events are cascading messages: Wolverine stores them in the outbox
    /// in the same transaction as the Account, then publishes them.
    /// </remarks>
    public static async Task<(AccountDetails Details, IReadOnlyList<IAccountEvent> Events)> Handle(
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

        return (AccountDetails.From(account), AccountIntegrationEventMapper.Map(account));
    }
}
