using System.Linq.Expressions;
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
    /// <summary>The one projection from the aggregate: EF Core translates it to SQL, <see cref="From"/> runs it in memory.</summary>
    public static readonly Expression<Func<Account, AccountDetails>> Projection = account => new AccountDetails(
        account.Id,
        account.HolderName.Value,
        account.Cpf.Value,
        account.Status,
        account.CreatedAt,
        account.UpdatedAt,
        account.Version);

    private static readonly Func<Account, AccountDetails> CompiledProjection = Projection.Compile();

    public static AccountDetails From(Account account)
    {
        ArgumentNullException.ThrowIfNull(account);
        return CompiledProjection(account);
    }
}
