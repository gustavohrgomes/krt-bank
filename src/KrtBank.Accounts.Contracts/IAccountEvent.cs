namespace KrtBank.Accounts.Contracts;

/// <summary>
/// What every Account integration event carries: the metadata consumers use for idempotency
/// (<see cref="EventId"/>) and ordering (<see cref="AccountVersion"/>), plus the full Account snapshot.
/// </summary>
/// <remarks>
/// Delivery is at-least-once and may be out of order. Within v1 only additive changes are allowed;
/// a breaking change becomes a v2 type published to a new exchange in parallel.
/// </remarks>
public interface IAccountEvent
{
    /// <summary>Idempotency key (Guid v7), stable across redeliveries.</summary>
    Guid EventId { get; }

    /// <summary>When the fact happened in the domain (UTC), not when it was published.</summary>
    DateTimeOffset OccurredAt { get; }

    /// <summary>The Account version after the change. <see cref="AccountOpened"/> is always 1.</summary>
    int AccountVersion { get; }

    Guid AccountId { get; }

    string HolderName { get; }

    /// <summary>Digits only.</summary>
    string Cpf { get; }

    AccountStatus Status { get; }

    DateTimeOffset CreatedAt { get; }

    DateTimeOffset UpdatedAt { get; }
}
