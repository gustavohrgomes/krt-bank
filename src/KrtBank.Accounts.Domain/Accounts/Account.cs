using KrtBank.Accounts.Domain.Accounts.Events;

namespace KrtBank.Accounts.Domain.Accounts;

/// <summary>
/// The Account aggregate. Every effective change raises a domain event and bumps
/// <see cref="Version"/> (the optimistic concurrency token and the <c>ETag</c>).
/// </summary>
public sealed class Account : AggregateRoot
{
    public const int InitialVersion = 1;

    // For EF Core materialization.
    private Account()
    {
        HolderName = null!;
        Cpf = null!;
    }

    private Account(Guid id, HolderName holderName, Cpf cpf, DateTimeOffset now)
    {
        Id = id;
        HolderName = holderName;
        Cpf = cpf;
        Status = AccountStatus.Active;
        CreatedAt = now;
        UpdatedAt = now;
        Version = InitialVersion;
    }

    public Guid Id { get; private set; }

    public HolderName HolderName { get; private set; }

    public Cpf Cpf { get; private set; }

    public AccountStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public int Version { get; private set; }

    /// <summary>Opens a new Account for the Holder. It is born Active.</summary>
    public static Account Open(HolderName holderName, Cpf cpf, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(holderName);
        ArgumentNullException.ThrowIfNull(cpf);

        now = ToMicroseconds(now);
        var account = new Account(Guid.CreateVersion7(now), holderName, cpf, now);
        account.Raise(new AccountOpenedDomainEvent(account.Id, now));
        return account;
    }

    /// <summary>Renames the Holder. The same (normalized) name is not a Change: nothing happens.</summary>
    public void ChangeHolderName(HolderName holderName, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(holderName);
        if (holderName == HolderName)
        {
            return;
        }

        HolderName = holderName;
        now = RecordChange(now);
        Raise(new AccountHolderNameChangedDomainEvent(Id, now));
    }

    /// <summary>Activates the Account. Activating an Active Account is not a Change: nothing happens.</summary>
    public void Activate(DateTimeOffset now)
    {
        if (Status == AccountStatus.Active)
        {
            return;
        }

        Status = AccountStatus.Active;
        now = RecordChange(now);
        Raise(new AccountActivatedDomainEvent(Id, now));
    }

    /// <summary>Deactivates the Account. Deactivating an Inactive Account is not a Change: nothing happens.</summary>
    public void Deactivate(DateTimeOffset now)
    {
        if (Status == AccountStatus.Inactive)
        {
            return;
        }

        Status = AccountStatus.Inactive;
        now = RecordChange(now);
        Raise(new AccountDeactivatedDomainEvent(Id, now));
    }

    /// <summary>Stamps an effective Change: new <see cref="UpdatedAt"/> and next <see cref="Version"/>.</summary>
    /// <returns>The truncated timestamp, for the domain event.</returns>
    private DateTimeOffset RecordChange(DateTimeOffset now)
    {
        UpdatedAt = ToMicroseconds(now);
        Version++;
        return UpdatedAt;
    }

    /// <summary>
    /// Timestamps keep microsecond precision (what the database stores), so the value returned
    /// at write time, the one read back and the one carried by events are identical.
    /// </summary>
    private static DateTimeOffset ToMicroseconds(DateTimeOffset value) =>
        value.AddTicks(-(value.Ticks % TimeSpan.TicksPerMicrosecond));
}
