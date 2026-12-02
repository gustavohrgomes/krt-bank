using System.ComponentModel.DataAnnotations;
using KrtBank.Accounts.Application.Accounts;
using KrtBank.Accounts.Domain.Accounts;

namespace KrtBank.Accounts.Api.Accounts;

/// <summary>Opens an Account. Every Account is born Active.</summary>
/// <remarks>A missing field is a 400 <c>ValidationProblemDetails</c>; the content rules belong to the domain.</remarks>
public sealed record OpenAccountRequest
{
    /// <summary>The Holder's full name.</summary>
    /// <example>Maria da Silva</example>
    [Required]
    public string? HolderName { get; init; }

    /// <summary>The Holder's CPF, with or without mask.</summary>
    /// <example>529.982.247-25</example>
    [Required]
    public string? Cpf { get; init; }
}

/// <summary>Renames the Holder. The CPF cannot be changed: there is no field for it.</summary>
public sealed record ChangeHolderNameRequest
{
    /// <summary>The Holder's new full name.</summary>
    /// <example>Maria Souza</example>
    [Required]
    public string? HolderName { get; init; }
}

/// <summary>An Account. Its version travels in the <c>ETag</c> header.</summary>
public sealed record AccountResponse
{
    /// <example>019acd3e-6f2a-7c41-9b8e-2f4a1d5c7e90</example>
    public required Guid Id { get; init; }

    /// <example>Maria da Silva</example>
    public required string HolderName { get; init; }

    /// <summary>Digits only, no mask.</summary>
    /// <example>52998224725</example>
    public required string Cpf { get; init; }

    /// <example>Active</example>
    public required AccountStatus Status { get; init; }

    /// <example>2026-11-30T12:00:00+00:00</example>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <example>2026-11-30T12:00:00+00:00</example>
    public required DateTimeOffset UpdatedAt { get; init; }

    public static AccountResponse From(AccountDetails details) => new()
    {
        Id = details.Id,
        HolderName = details.HolderName,
        Cpf = details.Cpf,
        Status = details.Status,
        CreatedAt = details.CreatedAt,
        UpdatedAt = details.UpdatedAt,
    };
}
