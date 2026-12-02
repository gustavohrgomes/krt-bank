using KrtBank.Accounts.Application.Accounts;
using ZiggyCreatures.Caching.Fusion;

namespace KrtBank.Accounts.Infrastructure.Caching;

/// <summary>
/// The Account read-by-Id cache (ADR 0002): one entry per Account under <c>conta:{id}:v1</c>.
/// Only found Accounts are cached; a miss (unknown or Removed) always goes back to the database.
/// </summary>
/// <remarks>
/// Reads are fail-open: with Redis down they fall back to L1 or the database. Evictions are strict: they throw
/// unless Redis (L2 and backplane) confirmed them, so the durable queue that calls them retries instead of
/// acknowledging an eviction that only happened in this process's memory.
/// </remarks>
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
    /// <exception cref="FusionCacheDistributedCacheException">L2 (Redis) did not confirm the removal.</exception>
    /// <exception cref="FusionCacheBackplaneException">The backplane did not take the notification.</exception>
    public ValueTask RemoveAsync(Guid accountId, CancellationToken cancellationToken) =>
        cache.RemoveAsync(KeyFor(accountId), Strict, cancellationToken);

    /// <summary>
    /// Removes the cached Account only when it is older than <paramref name="version"/>. A cold read that loaded
    /// the previous version before the change committed can write it back after <see cref="RemoveAsync"/> ran;
    /// this second, version-aware pass evicts that stale copy and keeps an up-to-date one.
    /// </summary>
    /// <remarks>
    /// L1 and L2 are checked separately: an up-to-date copy in this instance's memory says nothing about Redis,
    /// which may still hold the stale one. The L2 read is strict too, so an unreachable Redis throws instead of
    /// looking like "nothing to evict".
    /// </remarks>
    /// <exception cref="FusionCacheDistributedCacheException">L2 (Redis) could not be read or did not confirm the removal.</exception>
    /// <exception cref="FusionCacheBackplaneException">The backplane did not take the notification.</exception>
    public async ValueTask EvictIfStaleAsync(Guid accountId, int version, CancellationToken cancellationToken)
    {
        var key = KeyFor(accountId);

        var inMemory = await cache.TryGetAsync<AccountDetails?>(
            key, options => options.SkipDistributedCacheRead = true, cancellationToken);

        var inRedis = await cache.TryGetAsync<AccountDetails?>(
            key,
            options =>
            {
                Strict(options);
                options.SkipMemoryCacheRead = true;
                options.SkipMemoryCacheWrite = true;
            },
            cancellationToken);

        if (IsOlderThan(inMemory, version) || IsOlderThan(inRedis, version))
        {
            await RemoveAsync(accountId, cancellationToken);
        }
    }

    private static bool IsOlderThan(MaybeValue<AccountDetails?> cached, int version) =>
        cached.HasValue && cached.Value is { } account && account.Version < version;

    /// <summary>
    /// Waits for L2 and the backplane and surfaces their failures. By default FusionCache logs them, queues an
    /// in-memory auto-recovery and reports success; that queue does not survive a restart.
    /// </summary>
    private static void Strict(FusionCacheEntryOptions options)
    {
        options.ReThrowDistributedCacheExceptions = true;
        options.AllowBackgroundDistributedCacheOperations = false;
        options.DistributedCacheSoftTimeout = Timeout.InfiniteTimeSpan;
        options.DistributedCacheHardTimeout = Timeout.InfiniteTimeSpan;
        options.ReThrowBackplaneExceptions = true;
        options.AllowBackgroundBackplaneOperations = false;
    }
}
