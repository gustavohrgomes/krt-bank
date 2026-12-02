namespace KrtBank.Accounts.Domain.Accounts.Events;

public sealed record AccountDeactivatedDomainEvent(Guid AccountId, DateTimeOffset OccurredAt) : IDomainEvent;
