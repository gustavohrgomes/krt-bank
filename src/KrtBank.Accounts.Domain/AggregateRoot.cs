namespace KrtBank.Accounts.Domain;

/// <summary>
/// Keeps the domain events raised by an aggregate until the Application layer collects them
/// (and translates them into integration events).
/// </summary>
public abstract class AggregateRoot
{
    private readonly List<IDomainEvent> _domainEvents = [];

    public IReadOnlyList<IDomainEvent> DomainEvents => _domainEvents;

    public void ClearDomainEvents() => _domainEvents.Clear();

    protected void Raise(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);
}
