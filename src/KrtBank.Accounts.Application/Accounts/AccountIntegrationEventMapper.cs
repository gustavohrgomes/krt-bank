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

    private static IAccountEvent ToIntegrationEvent(Account account, IDomainEvent domainEvent) => domainEvent switch
    {
        AccountOpenedDomainEvent opened => new AccountOpened(
            NewEventId(opened),
            opened.OccurredAt,
            account.Version,
            account.Id,
            account.HolderName.Value,
            account.Cpf.Value,
            ToContract(account.Status),
            account.CreatedAt,
            account.UpdatedAt),
        AccountHolderNameChangedDomainEvent changed => Changed(account, changed, AccountChange.HolderNameChanged),
        AccountActivatedDomainEvent activated => Changed(account, activated, AccountChange.Activated),
        AccountDeactivatedDomainEvent deactivated => Changed(account, deactivated, AccountChange.Deactivated),
        AccountRemovedDomainEvent removed => new AccountRemoved(
            NewEventId(removed),
            removed.OccurredAt,
            account.Version,
            removed.OccurredAt,
            account.Id,
            account.HolderName.Value,
            account.Cpf.Value,
            ToContract(account.Status),
            account.CreatedAt,
            account.UpdatedAt),
        _ => throw new NotSupportedException(
            $"Domain event {domainEvent.GetType().Name} has no integration event mapping."),
    };

    /// <summary>Holder name changed, activated and deactivated collapse into one <see cref="AccountChanged"/>.</summary>
    private static AccountChanged Changed(Account account, IDomainEvent domainEvent, AccountChange change) => new(
        NewEventId(domainEvent),
        domainEvent.OccurredAt,
        account.Version,
        change,
        account.Id,
        account.HolderName.Value,
        account.Cpf.Value,
        ToContract(account.Status),
        account.CreatedAt,
        account.UpdatedAt);

    private static Guid NewEventId(IDomainEvent domainEvent) => Guid.CreateVersion7(domainEvent.OccurredAt);

    private static ContractStatus ToContract(DomainStatus status) => status switch
    {
        DomainStatus.Active => ContractStatus.Active,
        DomainStatus.Inactive => ContractStatus.Inactive,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };
}
