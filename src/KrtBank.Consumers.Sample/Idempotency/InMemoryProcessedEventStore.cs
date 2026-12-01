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
    private readonly ConcurrentDictionary<(string Area, Guid EventId), byte> _seenEvents = new();
    private readonly ConcurrentDictionary<(string Area, Guid AccountId), int> _lastVersions = new();

    public bool TryAccept(string area, IAccountEvent accountEvent)
    {
        ArgumentNullException.ThrowIfNull(accountEvent);

        var eventType = accountEvent.GetType().Name;

        if (!_seenEvents.TryAdd((area, accountEvent.EventId), 0))
        {
            LogDuplicate(logger, area, eventType, accountEvent.EventId, accountEvent.AccountId);
            return false;
        }

        if (!TryAdvanceVersion((area, accountEvent.AccountId), accountEvent.AccountVersion, out var lastVersion))
        {
            LogStale(logger, area, eventType, accountEvent.EventId, accountEvent.AccountId,
                accountEvent.AccountVersion, lastVersion);
            return false;
        }

        return true;
    }

    // Compare-and-swap so two listeners racing on the same Account never both win with older versions.
    private bool TryAdvanceVersion((string, Guid) key, int version, out int lastVersion)
    {
        while (true)
        {
            if (!_lastVersions.TryGetValue(key, out lastVersion))
            {
                if (_lastVersions.TryAdd(key, version))
                {
                    return true;
                }

                continue;
            }

            if (version <= lastVersion)
            {
                return false;
            }

            if (_lastVersions.TryUpdate(key, version, lastVersion))
            {
                return true;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "{Area} discarded duplicate {EventType} {EventId} for Account {AccountId}")]
    private static partial void LogDuplicate(ILogger logger, string area, string eventType, Guid eventId, Guid accountId);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "{Area} discarded stale {EventType} {EventId} for Account {AccountId}: version {AccountVersion} <= last seen {LastSeenVersion}")]
    private static partial void LogStale(ILogger logger, string area, string eventType, Guid eventId, Guid accountId,
        int accountVersion, int lastSeenVersion);
}
