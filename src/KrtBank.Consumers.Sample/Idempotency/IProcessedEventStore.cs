using KrtBank.Accounts.Contracts;

namespace KrtBank.Consumers.Sample.Idempotency;

/// <summary>
/// Guards a consumer Area against at-least-once delivery: an event is accepted at most once per Area
/// (by <see cref="IAccountEvent.EventId"/>) and only if it is newer than the last one seen for the Account
/// (by <see cref="IAccountEvent.AccountVersion"/>). Each Area keeps its own view, so the same event can be
/// accepted once by Fraud Prevention and once by Cards.
/// </summary>
public interface IProcessedEventStore
{
    /// <summary>Returns <c>true</c> when <paramref name="accountEvent"/> should be handled; logs and returns <c>false</c> otherwise.</summary>
    bool TryAccept(string area, IAccountEvent accountEvent);
}
