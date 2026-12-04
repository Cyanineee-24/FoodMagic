using FoodMagic.Models;

namespace FoodMagic.Services;

/// <summary>What someone chose for one cart item before pressing "Add bought items to fridge".</summary>
public sealed class CartChoice
{
    /// <summary>"bought", "not_bought", or null for not decided yet.</summary>
    public string? Status { get; set; }
    public string AmountText { get; set; } = "";

    /// <summary>The unit the amount was typed in; null means the ingredient's base unit.</summary>
    public UnitOption? Unit { get; set; }

    /// <summary>True once the person typed in the box (changing the unit then keeps their number).</summary>
    public bool Edited { get; set; }

    /// <summary>The typed amount in the base unit, or null if it isn't a number.</summary>
    public decimal? BaseAmount =>
        UnitService.ParseAmount(AmountText) is { } a ? UnitService.ToBase(a, Unit ?? new UnitOption("", 1)) : null;
}

/// <summary>Cart check-in rules, kept out of the page so they can be unit tested.</summary>
public static class CartMath
{
    /// <summary>Items that are part of the check-in (ones left off the list when it was saved are not).</summary>
    public static IReadOnlyList<GroceryTicketItem> CartItems(IEnumerable<GroceryTicketItem> items) =>
        items.Where(i => i.Included).OrderBy(i => i.Id).ToList();

    /// <summary>"3 of 5 checked": items already checked in plus ones decided on this page.</summary>
    public static (int Checked, int Total) Progress(IReadOnlyList<GroceryTicketItem> items, IReadOnlyDictionary<long, CartChoice> choices)
    {
        var done = items.Count(i => i.Status != "pending" || choices.GetValueOrDefault(i.Id)?.Status is not null);
        return (done, items.Count);
    }

    /// <summary>
    /// Checks the choices for pending items. Returns what to send (item, status, amount) and any errors by item id.
    /// "Bought" needs an amount above 0; "Not bought" ignores the amount; undecided items are left for later.
    /// </summary>
    public static (List<(long ItemId, string Status, decimal? Amount)> ToSend, Dictionary<long, string> Errors) Validate(
        IReadOnlyList<GroceryTicketItem> items, IReadOnlyDictionary<long, CartChoice> choices)
    {
        var send = new List<(long, string, decimal?)>();
        var errors = new Dictionary<long, string>();
        foreach (var item in items.Where(i => i.Status == "pending"))
        {
            if (!choices.TryGetValue(item.Id, out var choice) || choice.Status is null) continue;
            if (choice.Status == "not_bought")
            {
                send.Add((item.Id, "not_bought", null));
                continue;
            }

            var amount = choice.BaseAmount;
            if (amount is null or <= 0)
            {
                errors[item.Id] = "Enter how much you bought, or mark it not bought.";
            }
            else if (amount > 1_000_000)
            {
                errors[item.Id] = "That amount looks too big. Check the amount and unit.";
            }
            else
            {
                send.Add((item.Id, "bought", decimal.Round(amount.Value, 2)));
            }
        }
        return (send, errors);
    }

    /// <summary>
    /// A friendlier reading of the amount box, shown after an "=" sign. Null when there is nothing to add.
    /// Typed in the base unit: "44" g of sinigang mix → "2 packs"; "1500" g → "1.5 kg"; "130" g of garlic → "about 3 heads".
    /// Typed in another unit: always the base amount, "3" heads → "120 g".
    /// </summary>
    public static string? FriendlyHint(string amountText, Ingredient ingredient, UnitOption? unit = null)
    {
        unit ??= UnitService.BaseOption(ingredient);
        if (UnitService.ParseAmount(amountText) is not { } typed || typed <= 0) return null;
        var amount = UnitService.ToBase(typed, unit);
        var plain = $"{UnitService.Number(amount)} {ingredient.BaseUnit}";
        if (unit.Factor != 1) return plain;

        var friendly = UnitService.Format(amount, ingredient);
        if (friendly == plain) return null;
        // "130 g (about 3 heads)": the box already says 130 g, so only the part in brackets is new.
        return friendly.StartsWith(plain + " (", StringComparison.Ordinal) ? friendly[(plain.Length + 2)..^1] : friendly;
    }

    /// <summary>"50 g less than needed" / "100 g more than needed", or null when it matches.</summary>
    public static string? Difference(decimal needed, decimal? bought, Ingredient ingredient)
    {
        if (bought is not { } b || b <= 0 || b == needed) return null;
        var diff = Math.Abs(needed - b);
        var text = $"{UnitService.Number(diff)} {ingredient.BaseUnit}";
        return b < needed ? $"{text} less than needed" : $"{text} more than needed";
    }
}

/// <summary>Dashboard wording.</summary>
public static class DashboardText
{
    /// <summary>"Magandang umaga, Ana" before noon, "tanghali" around lunch, "hapon" in the afternoon, "gabi" from 6 pm (Manila time).</summary>
    public static string Greeting(DateTimeOffset now, string firstName)
    {
        var hour = PhTime.ToManila(now).Hour;
        var part = hour switch
        {
            < 4 => "gabi",
            < 11 => "umaga",
            < 13 => "tanghali",
            < 18 => "hapon",
            _ => "gabi",
        };
        return $"Magandang {part}, {firstName}";
    }

    /// <summary>"24 ingredients at home. Last updated by Ben today." / "Nothing in the fridge yet."</summary>
    public static string FridgeLine(IReadOnlyCollection<FridgeRow> rows, DateTimeOffset now)
    {
        var stocked = rows.Count(r => r.Quantity > 0);
        if (stocked == 0) return "Nothing in the fridge yet. Add what you have.";
        var count = stocked == 1 ? "1 ingredient at home." : $"{stocked} ingredients at home.";
        var latest = rows.MaxBy(r => r.UpdatedAt)!;
        var who = latest.UpdatedByName is { Length: > 0 } n ? $" by {n.Split(' ')[0]}" : "";
        var when = FridgeView.UpdatedLabel(latest.UpdatedAt, now) switch
        {
            "Today" => "today",
            "Yesterday" => "yesterday",
            var d => $"on {d}",
        };
        return $"{count} Last updated{who} {when}.";
    }

    /// <summary>"45 min · Serves 4 · Easy" for recipe cards.</summary>
    public static string RecipeFacts(RecipeDetail r)
    {
        var parts = new List<string>();
        var minutes = (r.PrepMinutes ?? 0) + (r.CookMinutes ?? 0);
        if (minutes == 0) minutes = r.ReadyInMinutes ?? 0;
        if (minutes > 0) parts.Add($"{minutes} min");
        parts.Add($"Serves {r.Servings}");
        if (!string.IsNullOrEmpty(r.Difficulty)) parts.Add(r.Difficulty);
        return string.Join(" · ", parts);
    }
}
