using System.Text;
using KrtBank.Accounts.Domain.Accounts;
using Wolverine.Attributes;

namespace KrtBank.Accounts.Application.Accounts;

/// <summary>
/// Lists Accounts with offset pagination, newest first. <paramref name="Page"/> is 1-based;
/// the HTTP layer guarantees the paging bounds. The CPF may come with or without mask.
/// </summary>
public sealed record ListAccounts(int Page, int PageSize, AccountStatus? Status = null, string? Cpf = null)
{
    /// <summary>Wolverine logs a failed query with <c>ToString()</c>: keep the CPF filter out of it.</summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"Page = {Page}, PageSize = {PageSize}, Status = {Status}, Cpf = ")
            .Append(Contracts.PersonalDataRedaction.RedactCpf(Cpf));
        return true;
    }
}

/// <summary>Optional filters of the listing. Null means "do not filter".</summary>
public sealed record AccountListFilter(AccountStatus? Status, Cpf? Cpf);

/// <summary>One page of the listing. <see cref="TotalCount"/> counts every match, not just this page.</summary>
public sealed record AccountPage(IReadOnlyList<AccountDetails> Items, int Page, int PageSize, int TotalCount);

/// <remarks><c>[NonTransactional]</c>: a read-only query needs no transaction (see <see cref="GetAccountHandler"/>).</remarks>
[NonTransactional]
public static class ListAccountsHandler
{
    /// <remarks>Not cached: only the read by Id goes through the cache (ADR 0002).</remarks>
    public static Task<AccountPage> Handle(
        ListAccounts query,
        IAccountQueries queries,
        CancellationToken cancellationToken)
    {
        var cpf = query.Cpf is null ? null : Domain.Accounts.Cpf.Create(query.Cpf);
        var filter = new AccountListFilter(query.Status, cpf);

        return queries.ListAsync(filter, query.Page, query.PageSize, cancellationToken);
    }
}
