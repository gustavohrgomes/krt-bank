namespace KrtBank.Accounts.Domain.Accounts.Events;

/// <summary>The Account was removed; <see cref="OccurredAt"/> is its <c>RemovedAt</c>.</summary>
public sealed record AccountRemovedDomainEvent(Guid AccountId, DateTimeOffset OccurredAt) : IDomainEvent;
