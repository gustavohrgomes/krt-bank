using System.Text;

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
    DateTimeOffset UpdatedAt) : IAccountEvent
{
    /// <summary>Keeps the Holder's personal data out of logs (see <see cref="PersonalDataRedaction"/>).</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"EventId = {EventId}, AccountId = {AccountId}, AccountVersion = {AccountVersion}, Status = {Status}, ")
            .AppendRedactedHolder(HolderName, Cpf);
        return true;
    }
}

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
    DateTimeOffset UpdatedAt) : IAccountEvent
{
    /// <summary>Keeps the Holder's personal data out of logs (see <see cref="PersonalDataRedaction"/>).</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"EventId = {EventId}, AccountId = {AccountId}, AccountVersion = {AccountVersion}, Change = {Change}, Status = {Status}, ")
            .AppendRedactedHolder(HolderName, Cpf);
        return true;
    }
}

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
    DateTimeOffset UpdatedAt) : IAccountEvent
{
    /// <summary>Keeps the Holder's personal data out of logs (see <see cref="PersonalDataRedaction"/>).</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"EventId = {EventId}, AccountId = {AccountId}, AccountVersion = {AccountVersion}, RemovedAt = {RemovedAt:O}, Status = {Status}, ")
            .AppendRedactedHolder(HolderName, Cpf);
        return true;
    }
}
