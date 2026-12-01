using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using KrtBank.Accounts.Application.Accounts;
using KrtBank.Accounts.Domain.Accounts;

namespace KrtBank.Accounts.Api.Accounts;

/// <summary>
/// Query string of the listing. Out-of-range <c>page</c>/<c>pageSize</c> values are rejected with
/// 400 <c>ValidationProblemDetails</c> (never clamped silently).
/// </summary>
public sealed record ListAccountsRequest
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    /// <summary>1-based page number. Default 1.</summary>
    /// <example>1</example>
    [Range(1, int.MaxValue)]
    [DefaultValue(1)]
    public int Page { get; init; } = 1;

    /// <summary>Items per page, from 1 to 100. Default 20.</summary>
    /// <example>20</example>
    [Range(1, MaxPageSize)]
    [DefaultValue(DefaultPageSize)]
    public int PageSize { get; init; } = DefaultPageSize;

    /// <summary>Only Accounts with this Status.</summary>
    /// <example>Active</example>
    [EnumDataType(typeof(AccountStatus))]
    public AccountStatus? Status { get; init; }

    /// <summary>Only the Account with this CPF (with or without mask): 0 or 1 item. An invalid CPF is a 400 <c>account.invalid_cpf</c>.</summary>
    /// <example>529.982.247-25</example>
    public string? Cpf { get; init; }

    public ListAccounts ToQuery() => new(Page, PageSize, Status, string.IsNullOrWhiteSpace(Cpf) ? null : Cpf);
}

/// <summary>One page of Accounts, newest first (<c>createdAt</c> desc, Id as tie-breaker).</summary>
public sealed record AccountPageResponse
{
    public required IReadOnlyList<AccountResponse> Items { get; init; }

    /// <example>1</example>
    public required int Page { get; init; }

    /// <example>20</example>
    public required int PageSize { get; init; }

    /// <summary>Every matching Account, across all pages.</summary>
    /// <example>1</example>
    public required int TotalCount { get; init; }

    public static AccountPageResponse From(AccountPage page) => new()
    {
        Items = page.Items.Select(AccountResponse.From).ToList(),
        Page = page.Page,
        PageSize = page.PageSize,
        TotalCount = page.TotalCount,
    };
}
