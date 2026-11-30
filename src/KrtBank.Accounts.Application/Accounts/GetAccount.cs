namespace KrtBank.Accounts.Application.Accounts;

/// <summary>Reads one Account by its Id.</summary>
public sealed record GetAccount(Guid AccountId);

public static class GetAccountHandler
{
    public static async Task<AccountDetails> Handle(
        GetAccount query,
        IAccountQueries queries,
        CancellationToken cancellationToken) =>
        await queries.GetByIdAsync(query.AccountId, cancellationToken)
        ?? throw AccountUseCaseErrors.NotFound(query.AccountId);
}
