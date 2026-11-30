using KrtBank.Accounts.Domain.Accounts;

namespace KrtBank.Accounts.Application.Accounts;

/// <summary>Read model of one Account. <see cref="Version"/> backs the HTTP <c>ETag</c>.</summary>
public sealed record AccountDetails(
    Guid Id,
    string HolderName,
    string Cpf,
    AccountStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    int Version)
{
    public static AccountDetails From(Account account) => new(
        account.Id,
        account.HolderName.Value,
        account.Cpf.Value,
        account.Status,
        account.CreatedAt,
        account.UpdatedAt,
        account.Version);
}
