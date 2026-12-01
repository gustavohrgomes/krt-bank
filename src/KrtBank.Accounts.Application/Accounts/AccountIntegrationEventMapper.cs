using KrtBank.Accounts.Contracts;
using KrtBank.Accounts.Domain;
using KrtBank.Accounts.Domain.Accounts;
using KrtBank.Accounts.Domain.Accounts.Events;
using ContractStatus = KrtBank.Accounts.Contracts.AccountStatus;
using DomainStatus = KrtBank.Accounts.Domain.Accounts.AccountStatus;

namespace KrtBank.Accounts.Application.Accounts;

/// <summary>
/// Translates the domain events pending on an Account into integration events, in one hop.
/// Each event carries the Account snapshot as it stands after the command and a fresh Guid v7 <c>eventId</c>.
/// </summary>
/// <remarks>
/// A command raises at most one domain event, so the snapshot and <see cref="Account.Version"/> are
/// the state right after that change. Map every new domain event type here; an unmapped one fails loudly
/// instead of silently never reaching consumers.
/// </remarks>
public static class AccountIntegrationEventMapper
{
    public static IReadOnlyList<IAccountEvent> Map(Account account)
    {
        ArgumentNullException.ThrowIfNull(account);

        return [.. account.DomainEvents.Select(domainEvent => ToIntegrationEvent(account, domainEvent))];
    }

    private static IAccountEvent ToIntegrationEvent(Account account, IDomainEvent domainEvent)
    {
        var eventId = NewEventId(domainEvent);
        var occurredAt = domainEvent.OccurredAt;
        var snapshot = AccountSnapshot.Of(account);

        return domainEvent switch
        {
            AccountOpenedDomainEvent => new AccountOpened(
                eventId, occurredAt, account.Version, snapshot.AccountId, snapshot.HolderName, snapshot.Cpf,
                snapshot.Status, snapshot.CreatedAt, snapshot.UpdatedAt),
            AccountHolderNameChangedDomainEvent => ToAccountChanged(AccountChange.HolderNameChanged),
            AccountActivatedDomainEvent => ToAccountChanged(AccountChange.Activated),
            AccountDeactivatedDomainEvent => ToAccountChanged(AccountChange.Deactivated),
            AccountRemovedDomainEvent => new AccountRemoved(
                eventId, occurredAt, account.Version, occurredAt, snapshot.AccountId, snapshot.HolderName,
                snapshot.Cpf, snapshot.Status, snapshot.CreatedAt, snapshot.UpdatedAt),
            _ => throw new NotSupportedException(
                $"Domain event {domainEvent.GetType().Name} has no integration event mapping."),
        };

        // Holder name changed, activated and deactivated collapse into one AccountChanged, told apart by its Change.
        AccountChanged ToAccountChanged(AccountChange change) => new(
            eventId, occurredAt, account.Version, change, snapshot.AccountId, snapshot.HolderName, snapshot.Cpf,
            snapshot.Status, snapshot.CreatedAt, snapshot.UpdatedAt);
    }
    private static Guid NewEventId(IDomainEvent domainEvent) => Guid.CreateVersion7(domainEvent.OccurredAt);

    /// <summary>The Account state every integration event carries, in contract types.</summary>
    private sealed record AccountSnapshot(
        Guid AccountId,
        string HolderName,
        string Cpf,
        ContractStatus Status,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt)
    {
        public static AccountSnapshot Of(Account account) => new(
            account.Id,
            account.HolderName.Value,
            account.Cpf.Value,
            ToContract(account.Status),
            account.CreatedAt,
            account.UpdatedAt);
    }
    private static ContractStatus ToContract(DomainStatus status) => status switch
    {
        DomainStatus.Active => ContractStatus.Active,
        DomainStatus.Inactive => ContractStatus.Inactive,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };
}
