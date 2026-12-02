using KrtBank.Accounts.Contracts;

namespace KrtBank.Consumers.Sample.Idempotency;

/// <summary>
/// Guards a consumer Area against at-least-once delivery: an event is handled at most once per Area
/// (by <see cref="IAccountEvent.EventId"/>) and only if it is newer than the last one handled for the Account
/// (by <see cref="IAccountEvent.AccountVersion"/>). <see cref="AccountOpened"/> is the exception to the version
/// check: there is no ordering across event types, so it may arrive after a change and must still be handled.
/// Each Area keeps its own view, so the same event can be
/// handled once by Fraud Prevention and once by Cards.
/// </summary>
public interface IProcessedEventStore
{
    /// <summary>
    /// Runs <paramref name="handle"/> when <paramref name="accountEvent"/> is neither a duplicate nor stale, and
    /// records it only after <paramref name="handle"/> returns. If <paramref name="handle"/> throws, nothing is
    /// recorded and the exception propagates, so the transport's retries (and then its dead-letter queue) apply.
    /// Returns <c>false</c> (and logs) when the event is discarded.
    /// </summary>
    bool TryProcess(string area, IAccountEvent accountEvent, Action handle);
}
