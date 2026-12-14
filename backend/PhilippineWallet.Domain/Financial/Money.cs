using System.Globalization;

namespace PhilippineWallet.Domain.Financial;

public readonly record struct Money
{
    public long Centavos { get; }

    private Money(long centavos) => Centavos = centavos;

    public static Money FromCentavos(long centavos)
    {
        if (centavos < 0) throw new ArgumentOutOfRangeException(nameof(centavos));
        return new Money(centavos);
    }

    public static bool TryParse(string? value, out Money money)
    {
        money = default;
        if (string.IsNullOrWhiteSpace(value)) return false;
        value = value.Trim();

        var parts = value.Split('.');
        if (parts.Length > 2 || !HasOnlyAsciiDigits(parts[0])) return false;
        if (!long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var pesos)) return false;

        var cents = 0L;
        if (parts.Length == 2)
        {
            if (parts[1].Length is < 1 or > 2 || !HasOnlyAsciiDigits(parts[1])) return false;
            if (!long.TryParse(parts[1].PadRight(2, '0'), NumberStyles.None, CultureInfo.InvariantCulture, out cents)) return false;
        }

        if (pesos > (long.MaxValue - cents) / 100) return false;
        money = FromCentavos((pesos * 100) + cents);
        return money.Centavos > 0;
    }

    private static bool HasOnlyAsciiDigits(string value) =>
        value.Length > 0 && value.All(char.IsAsciiDigit);

    public override string ToString() =>
        $"{Centavos / 100}.{(Centavos % 100).ToString("D2", CultureInfo.InvariantCulture)}";
}
