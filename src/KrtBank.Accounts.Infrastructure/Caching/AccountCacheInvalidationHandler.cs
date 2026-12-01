using KrtBank.Accounts.Contracts;
using Wolverine;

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
/// </remarks>
public static class AccountCacheInvalidationHandler
{
    public const string Queue = "account-cache-invalidation";

    /// <summary>Longest a stale copy written back by a racing cold read can survive.</summary>
    public static readonly TimeSpan RecheckDelay = TimeSpan.FromSeconds(5);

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
