using System.Text;

namespace KrtBank.Accounts.Contracts;

/// <summary>
/// How personal data (CPF, Holder name) shows up in logs: commands and events print themselves through
/// <c>ToString()</c> when a handler fails, so their records redact these fields instead of leaking them (LGPD).
/// </summary>
public static class PersonalDataRedaction
{
    /// <summary>What a redacted Holder name looks like.</summary>
    public const string Redacted = "***";

    /// <summary>
    /// Keeps only the two check digits of a CPF (<c>***.***.***-25</c>): enough to tell two logs apart,
    /// useless to identify anyone. Works on any input, masked, unmasked or invalid.
    /// </summary>
    public static string RedactCpf(string? cpf)
    {
        if (cpf is null)
        {
            return string.Empty;
        }

        var digits = cpf.Where(char.IsAsciiDigit).ToArray();
        return digits.Length >= 2 ? $"***.***.***-{digits[^2]}{digits[^1]}" : Redacted;
    }

    /// <summary>
    /// Appends <c>HolderName = ***, Cpf = ***.***.***-25</c> to a record's <c>PrintMembers</c>.
    /// </summary>
    public static StringBuilder AppendRedactedHolder(this StringBuilder builder, string? holderName, string? cpf) =>
        builder
            .Append("HolderName = ").Append(holderName is null ? string.Empty : Redacted)
            .Append(", Cpf = ").Append(RedactCpf(cpf));
}
