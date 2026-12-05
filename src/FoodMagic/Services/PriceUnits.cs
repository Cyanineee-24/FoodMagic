using FoodMagic.Models;

namespace FoodMagic.Services;

/// <summary>An amount a household price can be "per": "1 kg", "250 g", "1 head (40 g)". PerQuantity is in the base unit.</summary>
public sealed record PriceUnit(string Label, decimal PerQuantity);

/// <summary>
/// The amounts a household can set its own price per, on the Household prices page. Household prices are
/// stored as price_php for per_quantity base units, so the grocery maths doesn't change: ₱25 per head of
/// garlic is stored as ₱25 for 40 g.
/// </summary>
public static class PriceUnits
{
    /// <summary>
    /// The default price's own amount first (what the market or DTI quotes), then the usual market amounts
    /// for the base unit (1 kg, 500 g, 250 g · 1 L · 1 pc), then the ingredient's counting units (head,
    /// piece, pack, bundle). Spoons and cups aren't offered: nobody buys by the tablespoon.
    /// </summary>
    public static IReadOnlyList<PriceUnit> For(Ingredient ingredient, DefaultPrice? defaultPrice)
    {
        var list = new List<PriceUnit>();
        if (defaultPrice is { PerQuantity: > 0 }) list.Add(new(defaultPrice.PerLabel, defaultPrice.PerQuantity));

        switch (ingredient.BaseUnit)
        {
            case "g":
                list.Add(new("1 kg", 1000));
                list.Add(new("500 g", 500));
                list.Add(new("250 g", 250));
                break;
            case "ml":
                list.Add(new("1 L", 1000));
                list.Add(new("500 ml", 500));
                break;
            default:
                list.Add(new("1 pc", 1));
                break;
        }

        foreach (var unit in UnitService.Options(ingredient).Where(o => UnitService.IsCountUnit(o.Name)))
        {
            list.Add(new($"1 {unit.Name} ({UnitService.Number(unit.Factor)} {ingredient.BaseUnit})", unit.Factor));
        }

        return list.DistinctBy(u => u.PerQuantity).ToList();
    }

    /// <summary>
    /// The amount the price editor starts on: the household's own amount if it set one, else the default
    /// price's, else 1 kg / 1 L / 1 pc.
    /// </summary>
    public static decimal StartingPer(Ingredient ingredient, EffectivePrice? price) =>
        price is { Source: PriceSource.Household, PerQuantity: > 0 } ? price.PerQuantity
        : price?.Default?.PerQuantity is > 0 ? price.Default.PerQuantity
        : price is { PerQuantity: > 0 } ? price.PerQuantity
        : ingredient.BaseUnit == "pc" ? 1 : 1000;

    /// <summary>A price typed by the user ("45", "₱1,250.50"): more than ₱0 and at most ₱1,000,000, to the centavo. Null if not.</summary>
    public static decimal? ParsePrice(string? text)
    {
        var value = UnitService.ParseAmount((text ?? "").Replace("₱", "").Trim());
        return value is null or <= 0 or > 1_000_000 ? null : decimal.Round(value.Value, 2, MidpointRounding.AwayFromZero);
    }

    public const string PriceError = "Enter a price in pesos, like 45.";

    /// <summary>"1 kg", "1 head (40 g)", or the default's own label when the amount is the same. Unknown amounts: "300 g".</summary>
    public static string LabelFor(decimal perQuantity, Ingredient? ingredient, DefaultPrice? defaultPrice)
    {
        if (defaultPrice is not null && defaultPrice.PerQuantity == perQuantity) return defaultPrice.PerLabel;
        if (ingredient is not null && For(ingredient, defaultPrice).FirstOrDefault(u => u.PerQuantity == perQuantity) is { } match)
        {
            return match.Label;
        }
        return $"{UnitService.Number(perQuantity)} {ingredient?.BaseUnit ?? ""}".TrimEnd();
    }
}
