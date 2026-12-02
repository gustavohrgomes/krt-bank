using KrtBank.Accounts.Application.Accounts;
using KrtBank.Accounts.Infrastructure.Persistence;

namespace KrtBank.Accounts.Infrastructure.Caching;

/// <summary>
/// <see cref="IAccountQueries"/> with the read by Id behind <see cref="AccountCache"/>. The listing is
/// not cached. Public and concrete because Wolverine's generated handlers construct it directly.
/// </summary>
public sealed class CachedAccountQueries(AccountQueries database, AccountCache cache) : IAccountQueries
{
    public Task<AccountDetails?> GetByIdAsync(Guid accountId, CancellationToken cancellationToken) =>
        cache.GetOrLoadAsync(accountId, token => database.GetByIdAsync(accountId, token), cancellationToken);

    public Task<AccountPage> ListAsync(
        AccountListFilter filter, int page, int pageSize, CancellationToken cancellationToken) =>
        database.ListAsync(filter, page, pageSize, cancellationToken);
}
