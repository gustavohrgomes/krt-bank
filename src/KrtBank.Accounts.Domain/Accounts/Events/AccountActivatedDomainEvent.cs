namespace KrtBank.Accounts.Domain.Accounts.Events;

public sealed record AccountActivatedDomainEvent(Guid AccountId, DateTimeOffset OccurredAt) : IDomainEvent;
