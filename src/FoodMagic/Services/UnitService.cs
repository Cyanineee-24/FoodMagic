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
    /// A friendly way to say an amount, for showing it back:
    /// "3 heads" when it is a whole or half number (up to 20) of the ingredient's own unit;
    /// otherwise the amount, in kg/L from 1,000 g/ml up, plus roughly how many pieces that is:
    /// "1 kg", "1.25 kg", "130 g (about 3 heads)", "300 g (2 pieces)". Display only; nothing stored changes.
    /// </summary>
    public static string Format(decimal quantity, Ingredient ingredient)
    {
        if (quantity <= 0) return $"0 {ingredient.BaseUnit}";

        // Counting stops being friendly past about 20 ("37½ heads"): then it's just kg / grams.
        var counts = CountUnits(ingredient).Where(u => quantity / u.Factor <= MaxCount).ToList();
        if (counts.FirstOrDefault() is { } main && IsDisplayUnit(main, ingredient) && FitsHalves(quantity / main.Factor) is { } exact)
        {
            return $"{exact} {Plural(main.Name, quantity / main.Factor)}";
        }

        var text = Metric(quantity, ingredient);
        foreach (var unit in counts)
        {
            var n = quantity / unit.Factor;
            var whole = decimal.Round(n, MidpointRounding.AwayFromZero);
            if (n < 1 || whole < 1) continue;
            return FitsHalves(n) is { } halves
                ? $"{text} ({halves} {Plural(unit.Name, n)})"                         // 18 pc (1½ dozen), 20 g (4 cloves)
                : $"{text} (about {Number(whole)} {Plural(unit.Name, whole)})";
        }
        return text;
    }

    /// <summary>"1,234 g", "1.25 kg", "2 L", "6 pc": kg/L only when that loses nothing (at most 2 decimals).</summary>
    public static string Metric(decimal quantity, Ingredient ingredient)
    {
        var big = ingredient.BaseUnit switch { "g" => "kg", "ml" => "L", _ => null };
        if (big is not null && quantity >= 1000 && Options(ingredient).Any(o => o.Name == big)
            && quantity / 1000 == decimal.Round(quantity / 1000, 2))
        {
            return $"{Number(quantity / 1000)} {big}";
        }
        return $"{Number(quantity)} {ingredient.BaseUnit}";
    }

    // ---- Units people can type amounts in -------------------------------------------------------

    private const decimal MaxCount = 20;

    private static readonly HashSet<string> Measures = new(StringComparer.OrdinalIgnoreCase) { "g", "kg", "ml", "L", "tsp", "tbsp", "cup", "pc" };

    /// <summary>True for units that count things (head, clove, piece, pack), false for g, kg, ml, L, pc and spoons/cups.</summary>
    public static bool IsCountUnit(string name) => !Measures.Contains(name);

    /// <summary>
    /// The units an amount of this ingredient can be entered in, smallest first, base unit first:
    /// garlic → g, clove, head, kg. Comes from ingredient_units; if that wasn't loaded,
    /// kg/L plus the ingredient's display unit.
    /// </summary>
    public static IReadOnlyList<UnitOption> Options(Ingredient ingredient)
    {
        var extra = ingredient.Units ?? DefaultUnits(ingredient);
        return extra
            .Where(u => u.Factor > 0 && !string.Equals(u.Name, ingredient.BaseUnit, StringComparison.OrdinalIgnoreCase))
            .DistinctBy(u => u.Name, StringComparer.OrdinalIgnoreCase)
            .OrderBy(u => u.Factor)
            .ThenBy(u => u.Name, StringComparer.OrdinalIgnoreCase)
            .Prepend(BaseOption(ingredient))
            .ToList();
    }

    public static UnitOption BaseOption(Ingredient ingredient) => new(ingredient.BaseUnit, 1);

    /// <summary>The option with this name, or the base unit when the name is unknown or empty.</summary>
    public static UnitOption Option(Ingredient ingredient, string? name) =>
        Options(ingredient).FirstOrDefault(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase))
        ?? BaseOption(ingredient);

    private static List<UnitOption> DefaultUnits(Ingredient ingredient)
    {
        var list = new List<UnitOption>();
        if (ingredient.BaseUnit == "g") list.Add(new("kg", 1000));
        if (ingredient.BaseUnit == "ml") list.Add(new("L", 1000));
        if (ingredient.BaseUnit != "pc" && ingredient.DisplayUnit is { Length: > 0 } d && ingredient.GramsPerDisplayUnit is decimal per && per > 0)
        {
            list.Add(new(d == "pc" ? "piece" : d, per));
        }
        return list;
    }

    /// <summary>"g", "kg", "head (40 g)", "cup (240 ml)": what the unit dropdown shows.</summary>
    public static string OptionLabel(UnitOption option, Ingredient ingredient) =>
        option.Factor == 1 || option.Name is "kg" or "L"
            ? option.Name
            : $"{option.Name} ({Number(option.Factor)} {ingredient.BaseUnit})";

    /// <summary>What was typed, in the base unit, rounded to 2 decimals (the database keeps numeric amounts).</summary>
    public static decimal ToBase(decimal amount, UnitOption unit) => decimal.Round(amount * unit.Factor, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// The same amount written in another unit, for when the unit dropdown changes on a pre-filled box:
    /// "1,500" g → "1.5" kg. Text that isn't a number is left as it is.
    /// </summary>
    public static string Reexpress(string text, UnitOption from, UnitOption to)
    {
        if (ParseAmount(text) is not { } amount || from.Factor == to.Factor) return text;
        return Precise(amount * from.Factor / to.Factor);
    }

    /// <summary>"= 2,500 g" next to an amount typed in another unit, or null when it's already in the base unit.</summary>
    public static string? BaseHint(string text, UnitOption unit, Ingredient ingredient)
    {
        if (unit.Factor == 1 || ParseAmount(text) is not { } amount || amount <= 0) return null;
        return $"= {Number(ToBase(amount, unit))} {ingredient.BaseUnit}";
    }

    /// <summary>Like Number, but keeps up to 4 decimals so re-expressing an amount doesn't change it (1.234 kg).</summary>
    public static string Precise(decimal value) => decimal.Round(value, 4).ToString("#,0.####", Inv);

    // Units that count things (head, clove, piece, pack), the ingredient's own display unit first, then biggest first.
    private static List<UnitOption> CountUnits(Ingredient ingredient) =>
        Options(ingredient)
            .Where(o => !Measures.Contains(o.Name))
            .OrderByDescending(o => IsDisplayUnit(o, ingredient))
            .ThenByDescending(o => o.Factor)
            .ToList();

    private static bool IsDisplayUnit(UnitOption option, Ingredient ingredient) =>
        ingredient.DisplayUnit is { Length: > 0 } d
        && (string.Equals(option.Name, d, StringComparison.OrdinalIgnoreCase) || (d == "pc" && option.Name == "piece"));

    // "3", "2½" when the count is at least 1 and a whole or half number; otherwise null.
    private static string? FitsHalves(decimal count) =>
        count >= 1 && count * 2 == decimal.Round(count * 2) ? FormatCount(count) : null;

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

    /// <summary>
    /// How much −/+ change an amount shown in this unit: the usual base step (100 g, 1 pc, 1 head's worth)
    /// in the base unit, half a kg/L, otherwise 1 (1 clove, 1 cup).
    /// </summary>
    public static decimal StepIn(UnitOption unit, Ingredient ingredient) =>
        unit.Factor == 1 ? StepFor(ingredient)
        : unit.Name is "kg" or "L" ? 0.5m
        : 1;

    /// <summary>"100 g", "40 g (1 head)", "0.5 kg", "1 clove" for the −/+ buttons' labels.</summary>
    public static string StepLabelIn(UnitOption unit, Ingredient ingredient) =>
        unit.Factor == 1 ? StepLabel(ingredient) : $"{Number(StepIn(unit, ingredient))} {unit.Name}";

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
        if (count <= 1 || Measures.Contains(unit)) return unit;
        return unit switch
        {
            "loaf" => "loaves",
            "dozen" => "dozen",   // "2 dozen eggs"
            _ when unit.EndsWith('s') => unit,
            _ => unit + "s",
        };
    }
}
