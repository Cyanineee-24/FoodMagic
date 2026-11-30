using System.Globalization;

namespace FoodMagic.Services;

/// <summary>Formats Philippine peso amounts the way the mockups show them, e.g. ₱1,240 or ₱89.50.</summary>
public static class Money
{
    // Invariant culture uses the same separators as en-PH (1,240.50) and does not depend on OS locale data.
    private static readonly CultureInfo Ph = CultureInfo.InvariantCulture;

    /// <summary>Whole pesos drop the centavos (₱1,240); otherwise two decimals (₱89.50).</summary>
    public static string Peso(decimal amount)
    {
        var rounded = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        var sign = rounded < 0 ? "-" : "";
        var abs = Math.Abs(rounded);
        var number = abs == decimal.Truncate(abs)
            ? abs.ToString("#,0", Ph)
            : abs.ToString("#,0.00", Ph);
        return $"{sign}₱{number}";
    }
}
