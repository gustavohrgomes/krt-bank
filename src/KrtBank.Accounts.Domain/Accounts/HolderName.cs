namespace KrtBank.Accounts.Domain.Accounts;

/// <summary>
/// The Holder's name. Trimmed, with inner whitespace collapsed to single spaces,
/// between <see cref="MinLength"/> and <see cref="MaxLength"/> characters, made of
/// letters (accents included), spaces, apostrophes, hyphens and dots, with at least one letter.
/// </summary>
public sealed record HolderName
{
    public const int MinLength = 2;
    public const int MaxLength = 150;

    private HolderName(string value) => Value = value;

    public string Value { get; }

    public static HolderName Create(string? input)
    {
        var normalized = Normalize(input);

        if (normalized.Length is < MinLength or > MaxLength
            || !normalized.All(IsAllowed)
            || !normalized.Any(char.IsLetter))
        {
            throw new DomainException(
                AccountErrorCodes.InvalidHolderName,
                $"The holder name must have {MinLength} to {MaxLength} characters made of letters, spaces, apostrophes, hyphens or dots.");
        }

        return new HolderName(normalized);
    }

    public override string ToString() => Value;

    private static string Normalize(string? input) =>
        string.IsNullOrWhiteSpace(input)
            ? string.Empty
            : string.Join(' ', input.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static bool IsAllowed(char c) => char.IsLetter(c) || c is ' ' or '\'' or '-' or '.';
}
