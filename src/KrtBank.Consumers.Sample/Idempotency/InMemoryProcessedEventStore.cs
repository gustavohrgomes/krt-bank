using System.Collections.Concurrent;
using KrtBank.Accounts.Contracts;
using Microsoft.Extensions.Logging;

namespace KrtBank.Consumers.Sample.Idempotency;

/// <summary>
/// In-memory <see cref="IProcessedEventStore"/>. State is lost on restart, which is acceptable for the sample
/// consumers (the spec drops Wolverine's durable inbox on purpose: it dedups by envelope id and needs a database).
/// </summary>
public sealed partial class InMemoryProcessedEventStore(ILogger<InMemoryProcessedEventStore> logger) : IProcessedEventStore
{
    private readonly ConcurrentDictionary<(string Area, Guid AccountId), AccountProgress> _progress = new();

    public bool TryProcess(string area, IAccountEvent accountEvent, Action handle)
    {
        ArgumentNullException.ThrowIfNull(accountEvent);
        ArgumentNullException.ThrowIfNull(handle);

        var progress = _progress.GetOrAdd((area, accountEvent.AccountId), static _ => new AccountProgress());
        var eventType = accountEvent.GetType().Name;

        // One lock per Area and Account: deliveries for the same Account are checked, handled and recorded as a
        // unit, so two concurrent deliveries of the same event cannot both run the handler.
        lock (progress)
        {
            if (progress.SeenEvents.Contains(accountEvent.EventId))
            {
                LogDuplicate(logger, area, eventType, accountEvent.EventId, accountEvent.AccountId);
                return false;
            }

            // AccountOpened is never stale: it is a one-off fact (screening, card offer), not a snapshot that a newer
            // version supersedes. Each event type travels on its own queue, so the opening can arrive after a change.
            if (accountEvent is not AccountOpened
                && progress.LastVersion is { } lastVersion && accountEvent.AccountVersion <= lastVersion)
            {
                LogStale(logger, area, eventType, accountEvent.EventId, accountEvent.AccountId,
                    accountEvent.AccountVersion, lastVersion);
                return false;
            }

            handle();

            progress.SeenEvents.Add(accountEvent.EventId);
            progress.LastVersion = Math.Max(progress.LastVersion ?? 0, accountEvent.AccountVersion);
            return true;
        }
    }

    private sealed class AccountProgress
    {
        public HashSet<Guid> SeenEvents { get; } = [];

        public int? LastVersion { get; set; }
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "{Area} discarded duplicate {EventType} {IntegrationEventId} for Account {AccountId}")]
    private static partial void LogDuplicate(ILogger logger, string area, string eventType, Guid integrationEventId, Guid accountId);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "{Area} discarded stale {EventType} {IntegrationEventId} for Account {AccountId}: version {AccountVersion} <= last seen {LastSeenVersion}")]
    private static partial void LogStale(ILogger logger, string area, string eventType, Guid integrationEventId, Guid accountId,
        int accountVersion, int lastSeenVersion);
}
