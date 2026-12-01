using KrtBank.Accounts.Contracts;
using Wolverine;

namespace KrtBank.Accounts.Infrastructure.Caching;

/// <summary>
/// Evicts the cached Account when its own integration event comes out of the outbox (ADR 0002), so the
/// invalidation has the same at-least-once guarantee as the publication. Runs from a durable local queue.
/// </summary>
public static class AccountCacheInvalidationHandler
{
    public const string Queue = "account-cache-invalidation";

    public static ValueTask Handle(AccountChanged changed, AccountCache cache, CancellationToken cancellationToken) =>
        cache.RemoveAsync(changed.AccountId, cancellationToken);

    public static ValueTask Handle(AccountRemoved removed, AccountCache cache, CancellationToken cancellationToken) =>
        cache.RemoveAsync(removed.AccountId, cancellationToken);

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
        opts.LocalQueue(Queue).UseDurableInbox();
    }
}
