using JasperFx.Core;
using KrtBank.Accounts.Contracts;
using Wolverine;
using Wolverine.ErrorHandling;
using Wolverine.Runtime.Handlers;
using ZiggyCreatures.Caching.Fusion;

namespace KrtBank.Accounts.Infrastructure.Caching;

/// <summary>
/// Asks for a second, version-aware eviction of an Account's cache entry: anything older than
/// <paramref name="AccountVersion"/> is removed.
/// </summary>
public sealed record RecheckAccountCache(Guid AccountId, int AccountVersion);

/// <summary>
/// Evicts the cached Account when its own integration event comes out of the outbox (ADR 0002), so the
/// invalidation has the same at-least-once guarantee as the publication. Runs from a durable local queue.
/// </summary>
/// <remarks>
/// A cold read can load version N, the eviction for N+1 can run while it loads, and the read then writes N back.
/// To bound that race, each eviction schedules a <see cref="RecheckAccountCache"/> on the same durable queue,
/// which removes the entry only if it is still older than the event's version.
/// <para>
/// Both handlers fail unless Redis confirmed the eviction (see <see cref="AccountCache"/>), and
/// <see cref="Configure"/> retries that failure from the durable inbox for as long as Redis stays down. An
/// acknowledged message therefore means Redis no longer holds the stale copy; a restart cannot lose an eviction.
/// </para>
/// </remarks>
public static class AccountCacheInvalidationHandler
{
    public const string Queue = "account-cache-invalidation";

    /// <summary>Longest a stale copy written back by a racing cold read can survive.</summary>
    public static readonly TimeSpan RecheckDelay = TimeSpan.FromSeconds(5);

    /// <summary>Quick in-place retries for a Redis blip (failover, reconnect).</summary>
    public static readonly TimeSpan[] RedisBlipCooldowns = [100.Milliseconds(), 500.Milliseconds(), 2.Seconds()];

    /// <summary>
    /// Then durable, scheduled retries with backoff; the last delay repeats until Redis is back, however long the
    /// outage. Never dead-lettered: a dropped eviction would leave a stale Account in Redis for the whole TTL
    /// (~24h). The last delay bounds how long a stale copy outlives the outage.
    /// </summary>
    public static readonly TimeSpan[] RedisOutageRetryDelays = [5.Seconds(), 15.Seconds(), 30.Seconds(), 1.Minutes()];

    /// <summary>Wolverine convention: applied to every handler chain of this class.</summary>
    public static void Configure(HandlerChain chain)
    {
        ArgumentNullException.ThrowIfNull(chain);

        chain.OnException(IsRedisUnavailable, "Redis did not confirm the cache eviction")
            .RetryWithCooldown(RedisBlipCooldowns)
            .Then.ScheduleRetryIndefinitely(RedisOutageRetryDelays);
    }

    /// <summary>What <see cref="AccountCache"/>'s strict evictions throw when L2 or the backplane failed.</summary>
    public static bool IsRedisUnavailable(Exception exception) =>
        exception is FusionCacheDistributedCacheException or FusionCacheBackplaneException;

    public static Task<DeliveryMessage<RecheckAccountCache>> Handle(
        AccountChanged changed, AccountCache cache, CancellationToken cancellationToken) =>
        EvictAsync(changed.AccountId, changed.AccountVersion, cache, cancellationToken);

    public static Task<DeliveryMessage<RecheckAccountCache>> Handle(
        AccountRemoved removed, AccountCache cache, CancellationToken cancellationToken) =>
        EvictAsync(removed.AccountId, removed.AccountVersion, cache, cancellationToken);

    public static ValueTask Handle(RecheckAccountCache recheck, AccountCache cache, CancellationToken cancellationToken) =>
        cache.EvictIfStaleAsync(recheck.AccountId, recheck.AccountVersion, cancellationToken);

    /// <summary>
    /// Routes <see cref="AccountChanged"/> and <see cref="AccountRemoved"/> to the durable local queue as well.
    /// The explicit RabbitMQ rules turn off Wolverine's local routing for these types, so it must be explicit too.
    /// </summary>
    public static void InvalidateAccountCacheOnEvents(this WolverineOptions opts)
    {
        ArgumentNullException.ThrowIfNull(opts);

        opts.Discovery.IncludeType(typeof(AccountCacheInvalidationHandler));
        opts.PublishMessage<AccountChanged>().ToLocalQueue(Queue);
        opts.PublishMessage<AccountRemoved>().ToLocalQueue(Queue);
        opts.PublishMessage<RecheckAccountCache>().ToLocalQueue(Queue);
        opts.LocalQueue(Queue).UseDurableInbox();
    }

    private static async Task<DeliveryMessage<RecheckAccountCache>> EvictAsync(
        Guid accountId, int accountVersion, AccountCache cache, CancellationToken cancellationToken)
    {
        await cache.RemoveAsync(accountId, cancellationToken);
        return new RecheckAccountCache(accountId, accountVersion).DelayedFor(RecheckDelay);
    }
}
