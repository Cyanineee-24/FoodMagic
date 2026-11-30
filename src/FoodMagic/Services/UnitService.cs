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

    // ---- Converting recipe units into base units ------------------------------------------------

    private static readonly Dictionary<string, decimal> Grams = new(StringComparer.OrdinalIgnoreCase)
    {
        ["g"] = 1, ["gram"] = 1, ["grams"] = 1, ["gr"] = 1,
        ["kg"] = 1000, ["kilogram"] = 1000, ["kilograms"] = 1000,
        ["mg"] = 0.001m,
        ["oz"] = 28.35m, ["ounce"] = 28.35m, ["ounces"] = 28.35m,
        ["lb"] = 453.6m, ["lbs"] = 453.6m, ["pound"] = 453.6m, ["pounds"] = 453.6m,
    };

    private static readonly Dictionary<string, decimal> Millilitres = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ml"] = 1, ["milliliter"] = 1, ["milliliters"] = 1, ["millilitre"] = 1, ["millilitres"] = 1,
        ["l"] = 1000, ["liter"] = 1000, ["liters"] = 1000, ["litre"] = 1000, ["litres"] = 1000,
        ["tsp"] = 5, ["tsps"] = 5, ["teaspoon"] = 5, ["teaspoons"] = 5,
        ["tbsp"] = 15, ["tbsps"] = 15, ["tablespoon"] = 15, ["tablespoons"] = 15, ["tbs"] = 15,
        ["cup"] = 240, ["cups"] = 240,
        ["fl oz"] = 29.57m, ["fl. oz"] = 29.57m,
        ["pint"] = 473, ["pints"] = 473, ["quart"] = 946, ["quarts"] = 946,
    };

    private static readonly HashSet<string> Counts = new(StringComparer.OrdinalIgnoreCase)
    {
        "", "pc", "pcs", "piece", "pieces", "whole", "large", "medium", "small", "each", "item", "items",
    };

    /// <summary>Units the Add recipe form offers for an ingredient: its base unit, bigger/smaller kitchen units, and its friendly unit.</summary>
    public static IReadOnlyList<string> UnitsFor(Ingredient ingredient)
    {
        var units = ingredient.BaseUnit switch
        {
            "g" => new List<string> { "g", "kg" },
            "ml" => ["ml", "L", "tsp", "tbsp", "cup"],
            _ => ["pc"],
        };
        if (ingredient.DisplayUnit is { Length: > 0 } d && ingredient.GramsPerDisplayUnit is > 0 && !units.Contains(d))
        {
            units.Add(d);
        }
        return units;
    }

    /// <summary>
    /// Converts an amount in a recipe unit into the ingredient's base unit (g, ml or pc).
    /// Null when it can't be done sensibly (e.g. "3 slices" of ginger, or "4 servings" of salt).
    /// Weight and volume are treated as 1 g = 1 ml when they have to be crossed (close enough for
    /// sauces and liquids, which is what recipes measure that way).
    /// </summary>
    public static decimal? ToBase(decimal amount, string? unit, Ingredient ingredient)
    {
        if (amount < 0) return null;
        var u = (unit ?? "").Trim().TrimEnd('.');

        // The ingredient's own base unit or friendly unit ("1 head" of garlic).
        if (string.Equals(u, ingredient.BaseUnit, StringComparison.OrdinalIgnoreCase)) return amount;
        if (ingredient.DisplayUnit is { Length: > 0 } display && ingredient.GramsPerDisplayUnit is decimal per and > 0
            && (Same(u, display) || (display == "bundle" && Same(u, "bunch")) || (display == "head" && Same(u, "bulb"))))
        {
            return amount * per;
        }

        switch (ingredient.BaseUnit)
        {
            case "g":
                if (Grams.TryGetValue(u, out var g)) return amount * g;
                if (Millilitres.TryGetValue(u, out var mlAsG)) return amount * mlAsG;
                if (Same(u, "clove") && ingredient.Name.Contains("garlic", StringComparison.OrdinalIgnoreCase)) return amount * 5;
                if (Counts.Contains(u) && ingredient.GramsPerDisplayUnit is decimal each and > 0) return amount * each;
                return null;
            case "ml":
                if (Millilitres.TryGetValue(u, out var ml)) return amount * ml;
                if (Grams.TryGetValue(u, out var gAsMl)) return amount * gAsMl;
                return null;
            case "pc":
                return Counts.Contains(u) ? amount : null;
            default:
                return null;
        }
    }

    // "leaves" = "leaf", "bunches" = "bunch", "cloves" = "clove"
    private static bool Same(string a, string b) =>
        string.Equals(Singular(a), Singular(b), StringComparison.OrdinalIgnoreCase);

    public static string Singular(string word)
    {
        var w = word.Trim();
        // leaves → leaf, loaves → loaf, halves → half (but cloves, olives and chives just lose the s)
        if (w.EndsWith("aves", StringComparison.OrdinalIgnoreCase) || w.EndsWith("lves", StringComparison.OrdinalIgnoreCase)) return w[..^3] + "f";
        if (w.EndsWith("ches", StringComparison.OrdinalIgnoreCase) || w.EndsWith("shes", StringComparison.OrdinalIgnoreCase)
            || w.EndsWith("oes", StringComparison.OrdinalIgnoreCase)) return w[..^2];
        if (w.EndsWith("ies", StringComparison.OrdinalIgnoreCase)) return w[..^3] + "y";
        if (w.EndsWith('s') && !w.EndsWith("ss", StringComparison.OrdinalIgnoreCase)) return w[..^1];
        return w;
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
