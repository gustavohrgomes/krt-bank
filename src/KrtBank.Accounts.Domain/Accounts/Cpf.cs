namespace KrtBank.Accounts.Domain.Accounts;

/// <summary>
/// The Holder's CPF. Accepts input with or without mask and keeps only the 11 digits.
/// Immutable after the Account is opened.
/// </summary>
public sealed record Cpf
{
    private const int Length = 11;

    private Cpf(string value) => Value = value;

    /// <summary>The 11 digits, no mask.</summary>
    public string Value { get; }

    public static Cpf Create(string? input)
    {
        var digits = Normalize(input);

        if (digits is null || !HasValidCheckDigits(digits))
        {
            throw new DomainException(AccountErrorCodes.InvalidCpf, "The CPF is invalid.");
        }

        return new Cpf(digits);
    }

    public override string ToString() => Value;

    /// <summary>Strips the mask (<c>.</c>, <c>-</c> and spaces). Returns null when anything else is left.</summary>
    private static string? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        Span<char> buffer = stackalloc char[Length];
        var count = 0;

        foreach (var c in input)
        {
            if (c is '.' or '-' or ' ')
            {
                continue;
            }

            if (!char.IsAsciiDigit(c) || count == Length)
            {
                return null;
            }

            buffer[count++] = c;
        }

        return count == Length ? new string(buffer) : null;
    }

    private static bool HasValidCheckDigits(string digits)
    {
        if (digits.All(c => c == digits[0]))
        {
            return false;
        }

        return CheckDigit(digits, 9) == digits[9] - '0'
            && CheckDigit(digits, 10) == digits[10] - '0';
    }

    /// <summary>Mod-11 check digit over the first <paramref name="count"/> digits.</summary>
    private static int CheckDigit(string digits, int count)
    {
        var sum = 0;
        for (var i = 0; i < count; i++)
        {
            sum += (digits[i] - '0') * (count + 1 - i);
        }

        var remainder = sum % 11;
        return remainder < 2 ? 0 : 11 - remainder;
    }
}
