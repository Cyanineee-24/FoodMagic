using System.Text.RegularExpressions;
using FoodMagic.Models;

namespace FoodMagic.Services;

/// <summary>
/// Building a shopping list: merge the same ingredient across dishes, scale by people, subtract the
/// fridge, skip staples, and price each line. Pure functions, so they are unit tested.
/// </summary>
public static partial class GroceryMath
{
    /// <summary>
    /// Fresh food sold by weight or by the piece ("1 kg", "250 g", "15 pc (about 250 g)") can be bought in
    /// any amount. Everything else ("22 g pack", "155 g can", "1 bundle", "1 ear") comes in whole packs.
    /// </summary>
    public static bool IsSoldLoose(string perLabel) =>
        LooseLabel().IsMatch(perLabel.Trim()) && !PackWords().IsMatch(perLabel);

    /// <summary>
    /// For a price: DTI SRP items are packaged goods (a "500 g" pack of noodles), so always whole packs.
    /// A household's own price for the same amount follows the default it replaces; one set per its own
    /// amount follows that unit ("1 kg" by weight, "1 head (40 g)" whole heads). Otherwise the label decides.
    /// </summary>
    public static bool IsSoldLoose(EffectivePrice price)
    {
        if (price.Source == PriceSource.Household && price.Default is { } own && own.PerQuantity != price.PerQuantity)
        {
            return IsSoldLoose(price.PerLabel);
        }

        var source = price.Source == PriceSource.Household && price.Default is { } d
            ? EffectivePrice.ParseSource(d.Source)
            : price.Source;
        return source != PriceSource.DtiSrp && IsSoldLoose(price.PerLabel);
    }

    [GeneratedRegex(@"^\d+(\.\d+)?\s*(kg|g|l|ml|pc|pcs|piece|pieces)\b", RegexOptions.IgnoreCase)]
    private static partial Regex LooseLabel();

    [GeneratedRegex(@"\b(pack|packs|can|bottle|jar|bar|bars|loaf|sachet|cubes|sheets|leaves|bundle|tub|box)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PackWords();

    /// <summary>
    /// What to buy for a needed amount, and what it costs. Loose food: exactly the amount, the price
    /// rounded up to the peso. Packs: enough whole packs. No price: the amount, ₱0.
    /// </summary>
    public static (decimal Quantity, decimal Price) PriceFor(decimal needed, EffectivePrice? price)
    {
        if (needed <= 0) return (0, 0);
        if (price is null || price.PerQuantity <= 0) return (needed, 0);

        if (IsSoldLoose(price))
        {
            var cost = Math.Ceiling(needed / price.PerQuantity * price.PricePhp);
            return (needed, cost);
        }

        var packs = Math.Ceiling(needed / price.PerQuantity);
        return (packs * price.PerQuantity, packs * price.PricePhp);
    }

    /// <summary>
    /// An amount you can ask for at the market: whole pieces, and grams or ml rounded up to the next
    /// 10 (or 50 above 1 kg / 1 L). 133.33 g of radish becomes 140 g.
    /// </summary>
    public static decimal ShoppingAmount(decimal amount, string baseUnit)
    {
        if (amount <= 0) return 0;
        if (baseUnit == "pc") return Math.Ceiling(amount);
        var step = amount > 1000 ? 50 : 10;
        return Math.Ceiling(amount / step) * step;
    }

    /// <summary>
    /// A sensible amount when a recipe's amount is unknown (e.g. "a handful of parsley"):
    /// one friendly unit, else one pack, else 100 g / 100 ml / 1 piece.
    /// </summary>
    public static decimal GuessAmount(Ingredient ingredient, EffectivePrice? price)
    {
        if (ingredient.GramsPerDisplayUnit is decimal per and > 0) return per;
        if (price is not null && !IsSoldLoose(price) && price.PerQuantity > 0) return price.PerQuantity;
        return ingredient.BaseUnit == "pc" ? 1 : 100;
    }

    /// <summary>The shopping list for several dishes.</summary>
    public static GroceryList Build(
        IReadOnlyList<PlannedDish> dishes,
        IReadOnlyDictionary<long, FridgeRow> fridge,
        IReadOnlyDictionary<long, EffectivePrice> prices)
    {
        // Merge needs across dishes, remembering which dishes use each ingredient (first one leads).
        var needs = new Dictionary<long, (Ingredient Ingredient, decimal Known, bool Unknown, List<string> Dishes)>();
        var unpriced = new List<string>();
        foreach (var dish in dishes)
        {
            var check = RecipeMath.Check(dish.Recipe, dish.People, fridge);
            foreach (var line in check.Lines)
            {
                if (line.IsStaple) continue;
                if (line.Ingredient is null)
                {
                    if (!unpriced.Contains(line.Name, StringComparer.OrdinalIgnoreCase)) unpriced.Add(line.Name);
                    continue;
                }

                var id = line.Ingredient.Id;
                if (!needs.TryGetValue(id, out var n)) n = (line.Ingredient, 0, false, []);
                n.Known += line.Needed ?? 0;
                n.Unknown |= line.Needed is null;
                if (!n.Dishes.Contains(dish.Recipe.Name)) n.Dishes.Add(dish.Recipe.Name);
                needs[id] = n;
            }
        }

        var skipped = 0;
        var lines = new List<GroceryLine>();
        foreach (var (id, n) in needs)
        {
            var have = fridge.TryGetValue(id, out var row) ? row.Quantity : 0;
            prices.TryGetValue(id, out var price);

            decimal toBuy;
            var estimated = false;
            if (n.Known > 0)
            {
                toBuy = n.Known - have;
            }
            else
            {
                // Only unknown amounts: buy a sensible amount if there's none at home.
                toBuy = have > 0 ? 0 : GuessAmount(n.Ingredient, price);
                estimated = true;
            }

            if (toBuy <= 0)
            {
                skipped++;
                continue;
            }

            var shopping = ShoppingAmount(toBuy, n.Ingredient.BaseUnit);
            var (quantity, cost) = PriceFor(shopping, price);
            lines.Add(new GroceryLine(n.Ingredient, quantity, cost, price?.Source ?? PriceSource.None,
                n.Dishes[0], n.Dishes.Skip(1).ToList(), estimated, shopping));
        }

        var order = dishes.Select(d => d.Recipe.Name).Distinct().ToList();
        var groups = lines
            .GroupBy(l => l.FirstDish)
            .OrderBy(g => order.IndexOf(g.Key))
            .Select(g => new GroceryGroup(g.Key, g.OrderByDescending(l => l.Price).ThenBy(l => l.Ingredient.Name).ToList()))
            .ToList();
        return new GroceryList(groups, skipped, unpriced);
    }

    /// <summary>
    /// The list after the household sets a new price for one ingredient: that line's amount (whole packs or
    /// loose), cost and source are worked out again. Lines keep their places, so nothing jumps while you look.
    /// </summary>
    public static GroceryList Reprice(GroceryList list, long ingredientId, EffectivePrice price) =>
        list with
        {
            Groups = list.Groups.Select(g => g with
            {
                Lines = g.Lines.Select(l =>
                {
                    if (l.Ingredient.Id != ingredientId) return l;
                    var (quantity, cost) = PriceFor(l.ToBuy, price);
                    return l with { Quantity = quantity, Price = cost, Source = price.Source };
                }).ToList(),
            }).ToList(),
        };

    /// <summary>A saved ticket item with a new price: the same amount, re-rounded to the new price's packs, and its cost.</summary>
    public static (decimal Quantity, decimal Price) Reprice(GroceryTicketItem item, EffectivePrice price) =>
        PriceFor(item.QuantityNeeded, price);

    /// <summary>The plan page's per-dish estimate: what's missing for this one dish and its cost.</summary>
    public static DishEstimate Estimate(
        RecipeDetail recipe, int people, IReadOnlyDictionary<long, FridgeRow> fridge, IReadOnlyDictionary<long, EffectivePrice> prices)
    {
        var list = Build([new PlannedDish(recipe, people)], fridge, prices);
        return new DishEstimate(recipe, list.Lines.Count() + list.Unpriced.Count, list.Total);
    }

    /// <summary>
    /// What a ticket item actually cost: nothing if not bought; else its planned price scaled to the amount
    /// bought (the planned price when no amount was recorded).
    /// </summary>
    public static decimal SpentFor(GroceryTicketItem item)
    {
        if (item.Status != "bought") return 0;
        if (item.QuantityBought is not { } bought || item.QuantityNeeded <= 0) return item.PricePhp;
        return Math.Ceiling(item.PricePhp * bought / item.QuantityNeeded);
    }

    /// <summary>Budget left (negative when over).</summary>
    public static decimal Left(decimal budget, decimal total) => budget - total;

    /// <summary>Width of the budget bar, 0 to 100.</summary>
    public static int BarPercent(decimal budget, decimal total) =>
        budget <= 0 ? (total > 0 ? 100 : 0) : (int)Math.Clamp(Math.Round(total / budget * 100), 0, 100);
}
