using System.Text;

namespace KrtBank.Accounts.Domain.Accounts;

/// <summary>
/// The Holder's name. Trimmed, with inner whitespace collapsed to single spaces, in Unicode NFC
/// (an "e" followed by a combining acute becomes a single "é"), with typographic apostrophes and hyphens
/// folded to <c>'</c> and <c>-</c> (phone keyboards type "D’Ávila"), between <see cref="MinLength"/> and
/// <see cref="MaxLength"/> characters, made of letters (accents included), spaces, apostrophes, hyphens and dots,
/// with at least one letter.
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

    private static string Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var collapsed = string.Join(' ', input.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return string.Create(collapsed.Length, collapsed, static (span, source) =>
        {
            for (var i = 0; i < source.Length; i++)
            {
                span[i] = Fold(source[i]);
            }
        }).Normalize(NormalizationForm.FormC);
    }

    /// <summary>Folds the look-alike apostrophes and hyphens people actually type into the ASCII ones.</summary>
    private static char Fold(char c) => c switch
    {
        '\u2019' or '\u2018' or '\u02BC' or '\u00B4' or '`' => '\'', // ’ ‘ ʼ ´ `
        '\u2010' or '\u2011' => '-', // ‐ ‑ (Unicode hyphen, non-breaking hyphen)
        _ => c,
    };

    private static bool IsAllowed(char c) => char.IsLetter(c) || c is ' ' or '\'' or '-' or '.';
}
