namespace KrtBank.Accounts.Application.Accounts;

/// <summary>
/// Read side (light CQRS, same database): no-tracking projections straight to read models,
/// bypassing the aggregate.
/// </summary>
public interface IAccountQueries
{
    /// <summary>The Account, or null when it does not exist (or was Removed).</summary>
    Task<AccountDetails?> GetByIdAsync(Guid accountId, CancellationToken cancellationToken);
}
