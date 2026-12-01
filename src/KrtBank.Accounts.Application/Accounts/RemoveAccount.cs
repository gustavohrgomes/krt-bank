using KrtBank.Accounts.Contracts;
using KrtBank.Accounts.Domain.Accounts;

namespace KrtBank.Accounts.Application.Accounts;

/// <summary>Removes an Account (logical deletion, irreversible).</summary>
public sealed record RemoveAccount(Guid AccountId);

public static class RemoveAccountHandler
{
    /// <remarks>
    /// The repository never loads a Removed Account, so removing one twice is a plain
    /// <c>account.not_found</c>. No response body: the cascaded <c>AccountRemoved</c> goes to the outbox.
    /// </remarks>
    public static async Task<IReadOnlyList<IAccountEvent>> Handle(
        RemoveAccount command,
        IAccountRepository accounts,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var account = await accounts.GetByIdAsync(command.AccountId, cancellationToken)
            ?? throw AccountUseCaseErrors.NotFound(command.AccountId);

        account.Remove(clock.GetUtcNow());

        return AccountIntegrationEventMapper.Map(account);
    }
}
