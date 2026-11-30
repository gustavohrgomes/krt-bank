namespace KrtBank.Accounts.Domain.Accounts.Events;

public sealed record AccountOpenedDomainEvent(Guid AccountId, DateTimeOffset OccurredAt) : IDomainEvent;
