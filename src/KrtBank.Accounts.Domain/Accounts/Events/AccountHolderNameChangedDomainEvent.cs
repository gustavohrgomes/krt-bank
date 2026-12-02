namespace KrtBank.Accounts.Domain.Accounts.Events;

public sealed record AccountHolderNameChangedDomainEvent(Guid AccountId, DateTimeOffset OccurredAt) : IDomainEvent;
