namespace KrtBank.Accounts.Contracts;

/// <summary>An Account was opened. Published to <see cref="AccountEventTopology.AccountOpenedExchange"/>.</summary>
public sealed record AccountOpened(
    Guid EventId,
    DateTimeOffset OccurredAt,
    int AccountVersion,
    Guid AccountId,
    string HolderName,
    string Cpf,
    AccountStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt) : IAccountEvent;

/// <summary>
/// An Account changed: Holder name, activation or deactivation, told apart by <see cref="Change"/>.
/// Published to <see cref="AccountEventTopology.AccountChangedExchange"/>.
/// </summary>
public sealed record AccountChanged(
    Guid EventId,
    DateTimeOffset OccurredAt,
    int AccountVersion,
    AccountChange Change,
    Guid AccountId,
    string HolderName,
    string Cpf,
    AccountStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt) : IAccountEvent;

/// <summary>An Account was removed (irreversible). Published to <see cref="AccountEventTopology.AccountRemovedExchange"/>.</summary>
public sealed record AccountRemoved(
    Guid EventId,
    DateTimeOffset OccurredAt,
    int AccountVersion,
    DateTimeOffset RemovedAt,
    Guid AccountId,
    string HolderName,
    string Cpf,
    AccountStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt) : IAccountEvent;
