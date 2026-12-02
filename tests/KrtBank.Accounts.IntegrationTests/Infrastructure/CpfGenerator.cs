namespace KrtBank.Accounts.IntegrationTests.Infrastructure;

/// <summary>
/// Valid, unique-per-run CPFs, so tests sharing one database never collide on the unique index.
/// </summary>
public static class CpfGenerator
{
    private static int _sequence = Random.Shared.Next(1_000_000, 90_000_000);

    /// <summary>11 digits with valid check digits.</summary>
    public static string Next()
    {
        var baseDigits = Interlocked.Increment(ref _sequence).ToString("D9", System.Globalization.CultureInfo.InvariantCulture);
        var first = CheckDigit(baseDigits);
        var second = CheckDigit(baseDigits + first);
        return $"{baseDigits}{first}{second}";
    }

    private static int CheckDigit(string digits)
    {
        var sum = 0;
        for (var i = 0; i < digits.Length; i++)
        {
            sum += (digits[i] - '0') * (digits.Length + 1 - i);
        }

        var remainder = sum % 11;
        return remainder < 2 ? 0 : 11 - remainder;
    }
}
