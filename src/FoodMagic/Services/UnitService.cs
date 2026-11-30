using System.Globalization;
using FoodMagic.Models;

namespace FoodMagic.Services;

/// <summary>
/// Amounts are stored in each ingredient's base unit (g, ml or pc). This turns them into labels people
/// recognise ("3 heads", "1,200 g"). Display only: nothing here changes what is stored.
/// Phase 4 adds converting recipe units (cups, tbsp, lbs) into base units.
/// </summary>
public static class UnitService
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>"grams", "ml" or "pieces", for labels like "Tracked in grams".</summary>
    public static string UnitWord(string baseUnit) => baseUnit switch
    {
        "g" => "grams",
        "ml" => "ml",
        "pc" => "pieces",
        _ => baseUnit,
    };

    /// <summary>"g (grams)", "ml (millilitres)", "pc (pieces)" for the read-only unit box.</summary>
    public static string UnitLabel(string baseUnit) => baseUnit switch
    {
        "g" => "g (grams)",
        "ml" => "ml (millilitres)",
        "pc" => "pc (pieces)",
        _ => baseUnit,
    };

    /// <summary>
    /// "1,200 g", "6 pc", or the friendly unit when the amount is a whole or half number of them
    /// ("3 heads", "1½ bundles"). Anything else stays in the base unit so nothing is rounded away.
    /// </summary>
    public static string Format(decimal quantity, Ingredient ingredient)
    {
        if (ingredient.DisplayUnit is { Length: > 0 } unit && ingredient.GramsPerDisplayUnit is > 0 && quantity > 0)
        {
            var count = quantity / ingredient.GramsPerDisplayUnit.Value;
            var halves = count * 2;
            if (count >= 1 && halves == decimal.Round(halves))
            {
                return $"{FormatCount(count)} {Plural(unit, count)}";
            }
        }

        return $"{Number(quantity)} {ingredient.BaseUnit}";
    }

    /// <summary>1,200 / 2.5 / 0.25: thousands separators, up to 2 decimals, no trailing zeros.</summary>
    public static string Number(decimal value) => decimal.Round(value, 2).ToString("#,0.##", Inv);

    /// <summary>
    /// How much the −/+ buttons change the amount: one friendly unit (a head of garlic), otherwise
    /// 1 piece or 100 g / 100 ml.
    /// </summary>
    public static decimal StepFor(Ingredient ingredient)
    {
        if (ingredient.GramsPerDisplayUnit is > 0 && ingredient.DisplayUnit is { Length: > 0 } && ingredient.BaseUnit != "pc")
        {
            return ingredient.GramsPerDisplayUnit.Value;
        }

        return ingredient.BaseUnit == "pc" ? 1 : 100;
    }

    /// <summary>"100 g", "1 pc", "40 g (1 head)" for the −/+ buttons' labels.</summary>
    public static string StepLabel(Ingredient ingredient)
    {
        var step = StepFor(ingredient);
        var text = $"{Number(step)} {ingredient.BaseUnit}";
        return ingredient.DisplayUnit is { Length: > 0 } unit && ingredient.GramsPerDisplayUnit == step
            ? $"{text} (1 {unit})"
            : text;
    }

    /// <summary>Parses what someone typed as an amount. Accepts "250", "1,200", "2.5". Null if it isn't a number.</summary>
    public static decimal? ParseAmount(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var cleaned = text.Trim().Replace(",", "").Replace(" ", "");
        return decimal.TryParse(cleaned, NumberStyles.AllowDecimalPoint, Inv, out var value) ? value : null;
    }

    private static string FormatCount(decimal count)
    {
        var whole = decimal.Truncate(count);
        if (count == whole) return Number(whole);
        return whole == 0 ? "½" : $"{Number(whole)}½";
    }

    private static string Plural(string unit, decimal count)
    {
        if (count <= 1 || unit == "pc") return unit;
        return unit switch
        {
            "loaf" => "loaves",
            _ when unit.EndsWith('s') => unit,
            _ => unit + "s",
        };
    }
}
