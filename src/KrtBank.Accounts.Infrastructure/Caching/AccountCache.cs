using KrtBank.Accounts.Application.Accounts;
using ZiggyCreatures.Caching.Fusion;

namespace KrtBank.Accounts.Infrastructure.Caching;

/// <summary>
/// The Account read-by-Id cache (ADR 0002): one entry per Account under <c>conta:{id}:v1</c>.
/// Only found Accounts are cached; a miss (unknown or Removed) always goes back to the database.
/// </summary>
public sealed class AccountCache(IFusionCache cache)
{
    public static string KeyFor(Guid accountId) => $"conta:{accountId}:v1";

    /// <summary>
    /// The cached Account, or the result of <paramref name="load"/> on a miss. Concurrent misses on the
    /// same key run <paramref name="load"/> once per instance (stampede protection).
    /// </summary>
    public async Task<AccountDetails?> GetOrLoadAsync(
        Guid accountId,
        Func<CancellationToken, Task<AccountDetails?>> load,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(load);

        return await cache.GetOrSetAsync<AccountDetails?>(
            KeyFor(accountId),
            async (context, token) =>
            {
                var account = await load(token);
                if (account is null)
                {
                    // No negative caching: a 404 is never cached.
                    context.Options.SkipMemoryCacheWrite = true;
                    context.Options.SkipDistributedCacheWrite = true;
                }

                return account;
            },
            token: cancellationToken);
    }

    /// <summary>
    /// Evicts the Account from L1 and L2 and tells the other instances through the backplane.
    /// Never <c>Expire</c>: an expired entry is still a fail-safe fallback, and a changed or Removed
    /// Account must not come back through it.
    /// </summary>
    public ValueTask RemoveAsync(Guid accountId, CancellationToken cancellationToken) =>
        cache.RemoveAsync(KeyFor(accountId), token: cancellationToken);

    /// <summary>
    /// Removes the cached Account only when it is older than <paramref name="version"/>. A cold read that loaded
    /// the previous version before the change committed can write it back after <see cref="RemoveAsync"/> ran;
    /// this second, version-aware pass evicts that stale copy and keeps an up-to-date one.
    /// </summary>
    public async ValueTask EvictIfStaleAsync(Guid accountId, int version, CancellationToken cancellationToken)
    {
        var cached = await cache.TryGetAsync<AccountDetails?>(KeyFor(accountId), token: cancellationToken);
        if (cached.HasValue && cached.Value is { } account && account.Version < version)
        {
            await RemoveAsync(accountId, cancellationToken);
        }
    }
}
