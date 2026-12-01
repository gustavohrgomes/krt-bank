namespace KrtBank.Accounts.Application.Accounts;

/// <summary>
/// Read side (light CQRS, same database): no-tracking projections straight to read models,
/// bypassing the aggregate.
/// </summary>
public interface IAccountQueries
{
    /// <summary>The Account, or null when it does not exist (or was Removed).</summary>
    Task<AccountDetails?> GetByIdAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// One page of the Accounts matching <paramref name="filter"/>, ordered by <c>CreatedAt</c> desc
    /// with the Id (v7) as tie-breaker, so the order is stable across pages.
    /// </summary>
    Task<AccountPage> ListAsync(AccountListFilter filter, int page, int pageSize, CancellationToken cancellationToken);
}
