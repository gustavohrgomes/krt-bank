using Wolverine.Attributes;

namespace KrtBank.Accounts.Application.Accounts;

/// <summary>Reads one Account by its Id.</summary>
public sealed record GetAccount(Guid AccountId);

/// <remarks>
/// <c>[NonTransactional]</c>: <c>AutoApplyTransactions</c> would otherwise open an EF Core transaction because
/// <see cref="IAccountQueries"/> reaches the DbContext, so even a cache hit would need the database (ADR 0002).
/// </remarks>
[NonTransactional]
public static class GetAccountHandler
{
    public static async Task<AccountDetails> Handle(
        GetAccount query,
        IAccountQueries queries,
        CancellationToken cancellationToken) =>
        await queries.GetByIdAsync(query.AccountId, cancellationToken)
        ?? throw AccountUseCaseErrors.NotFound(query.AccountId);
}
