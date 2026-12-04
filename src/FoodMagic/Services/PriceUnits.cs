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
