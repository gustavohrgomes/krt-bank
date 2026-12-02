using KrtBank.Accounts.Contracts;
using KrtBank.Accounts.Domain.Accounts;

namespace KrtBank.Accounts.Application.Accounts;

/// <summary>
/// Removes an Account (logical deletion, irreversible). <paramref name="ExpectedVersion"/> comes from
/// <c>If-Match</c>; null means "any version".
/// </summary>
public sealed record RemoveAccount(Guid AccountId, int? ExpectedVersion = null);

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
        var account = await accounts.GetExistingAtVersionAsync(command.AccountId, command.ExpectedVersion, cancellationToken);

        account.Remove(clock.GetUtcNow());

        return AccountIntegrationEventMapper.Map(account);
    }
}
