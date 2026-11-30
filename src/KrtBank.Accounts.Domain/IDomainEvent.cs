namespace KrtBank.Accounts.Domain;

/// <summary>A fact that happened inside an aggregate. Thin: identity and time only.</summary>
public interface IDomainEvent
{
    DateTimeOffset OccurredAt { get; }
}
