using KrtBank.Accounts.Contracts;
using KrtBank.Accounts.Domain.Accounts;

namespace KrtBank.Accounts.Application.Accounts;

/// <summary>Loading an Account for a command: a missing or Removed Account is <c>account.not_found</c>.</summary>
internal static class AccountRepositoryExtensions
{
    /// <summary>The live Account, or <c>account.not_found</c> (the repository never loads a Removed one).</summary>
    public static async Task<Account> GetExistingAsync(
        this IAccountRepository accounts, Guid accountId, CancellationToken cancellationToken) =>
        await accounts.GetByIdAsync(accountId, cancellationToken)
            ?? throw AccountUseCaseErrors.NotFound(accountId);

    /// <summary>
    /// The live Account, checked against the <c>If-Match</c> version before any change
    /// (<c>account.precondition_failed</c>). A null <paramref name="expectedVersion"/> accepts any version.
    /// </summary>
    public static async Task<Account> GetExistingAtVersionAsync(
        this IAccountRepository accounts, Guid accountId, int? expectedVersion, CancellationToken cancellationToken)
    {
        var account = await accounts.GetExistingAsync(accountId, cancellationToken);

        if (expectedVersion is { } expected && expected != account.Version)
        {
            throw AccountUseCaseErrors.PreconditionFailed(accountId, expected, account.Version);
        }

        return account;
    }
}

/// <summary>What a command handler that answers with the Account returns.</summary>
internal static class AccountCommandResult
{
    /// <summary>The Account as it stands (its Version is the new ETag) and the integration events to cascade.</summary>
    public static (AccountDetails Details, IReadOnlyList<IAccountEvent> Events) DetailsAndEvents(Account account) =>
        (AccountDetails.From(account), AccountIntegrationEventMapper.Map(account));
}
