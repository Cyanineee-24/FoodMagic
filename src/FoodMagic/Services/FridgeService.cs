using System.Globalization;
using System.Text.Json;
using FoodMagic.Models;
using static Supabase.Postgrest.Constants;

namespace FoodMagic.Services;

/// <summary>
/// The household fridge. Reads and writes run as the signed-in user, so Row Level Security keeps
/// them inside the household. Adding goes through the fridge_add database function so amounts
/// added at the same moment by two people are both counted.
/// </summary>
public sealed class FridgeService(CurrentUser currentUser, HouseholdService households, IngredientCatalog catalog)
{
    public async Task<IReadOnlyList<Ingredient>> GetIngredientsAsync() =>
        await catalog.GetAllAsync(await currentUser.GetClientAsync(), (await households.GetMeAsync()).Household?.Id);

    /// <summary>
    /// Adds an ingredient only this household sees (and its optional price), then returns it from the
    /// refreshed list so the form can select it.
    /// </summary>
    public async Task<Ingredient> CreateIngredientAsync(NewIngredient ingredient)
    {
        var me = await households.GetMeAsync();
        if (me.Household is null) throw new InvalidOperationException("You need a household to add ingredients.");

        var client = await currentUser.GetClientAsync();
        var response = await client.Rpc("create_household_ingredient", new Dictionary<string, object?>
        {
            ["p_name"] = ingredient.Name,
            ["p_category"] = ingredient.Category,
            ["p_base_unit"] = ingredient.BaseUnit,
            ["p_price"] = ingredient.Price,
            ["p_per_quantity"] = ingredient.PerQuantity,
        });
        var id = long.Parse((response.Content ?? "").Trim().Trim('"'), CultureInfo.InvariantCulture);

        catalog.Invalidate(me.Household.Id);
        var all = await catalog.GetAllAsync(client, me.Household.Id);
        return all.FirstOrDefault(i => i.Id == id)
            ?? throw new InvalidOperationException("The new ingredient was saved but couldn't be loaded. Reload the page.");
    }

    /// <summary>Everything in the fridge, most recently updated first.</summary>
    public async Task<IReadOnlyList<FridgeRow>> GetItemsAsync()
    {
        var me = await households.GetMeAsync();
        if (me.Household is null) return [];

        var client = await currentUser.GetClientAsync();
        var itemsTask = client.From<FridgeItem>()
            .Filter("household_id", Operator.Equals, me.Household.Id.ToString())
            .Get();
        var ingredientsTask = catalog.GetAllAsync(client, me.Household.Id);
        var membersTask = households.GetMembersAsync();
        await Task.WhenAll(itemsTask, ingredientsTask, membersTask);

        var ingredients = ingredientsTask.Result.ToDictionary(i => i.Id);
        var names = membersTask.Result.ToDictionary(m => m.Id, m => m.Name);
        return FridgeView.Join(itemsTask.Result.Models, ingredients, names);
    }

    /// <summary>Adds an amount (in the ingredient's base unit). Returns the new total.</summary>
    public async Task<decimal> AddAsync(Ingredient ingredient, decimal amount, bool staple)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount), "Enter an amount above 0.");

        var client = await currentUser.GetClientAsync();
        var response = await client.Rpc("fridge_add", new Dictionary<string, object?>
        {
            ["p_ingredient_id"] = ingredient.Id,
            ["p_amount"] = amount,
            ["p_is_staple"] = FridgeView.StapleOverride(staple, ingredient),
            ["p_set_staple"] = true,
        });
        return ReadQuantity(response.Content);
    }

    /// <summary>Sets the exact amount and staple setting (the Edit dialog).</summary>
    public async Task UpdateAsync(Ingredient ingredient, decimal quantity, bool staple)
    {
        if (quantity < 0) throw new ArgumentOutOfRangeException(nameof(quantity), "The amount can't be below 0.");

        var client = await currentUser.GetClientAsync();
        await client.Rpc("fridge_set", new Dictionary<string, object?>
        {
            ["p_ingredient_id"] = ingredient.Id,
            ["p_quantity"] = quantity,
            ["p_is_staple"] = FridgeView.StapleOverride(staple, ingredient),
        });
    }

    /// <summary>
    /// Undo for a removed row: puts back the same amount and staple setting. fridge_set only changes a row
    /// that exists, so this uses fridge_add (and, for a "ran out" row of 0, adds 1 then sets it back to 0).
    /// </summary>
    public async Task RestoreAsync(FridgeRow row)
    {
        var client = await currentUser.GetClientAsync();
        await client.Rpc("fridge_add", new Dictionary<string, object?>
        {
            ["p_ingredient_id"] = row.IngredientId,
            ["p_amount"] = row.Quantity > 0 ? row.Quantity : 1,
            ["p_is_staple"] = row.StapleOverride,
            ["p_set_staple"] = true,
        });
        if (row.Quantity <= 0)
        {
            await client.Rpc("fridge_set", new Dictionary<string, object?>
            {
                ["p_ingredient_id"] = row.IngredientId,
                ["p_quantity"] = 0m,
                ["p_is_staple"] = row.StapleOverride,
            });
        }
    }

    public async Task RemoveAsync(long ingredientId)
    {
        var me = await households.GetMeAsync();
        if (me.Household is null) return;

        var client = await currentUser.GetClientAsync();
        await client.From<FridgeItem>()
            .Filter("household_id", Operator.Equals, me.Household.Id.ToString())
            .Filter("ingredient_id", Operator.Equals, ingredientId.ToString(CultureInfo.InvariantCulture))
            .Delete();
    }

    private static decimal ReadQuantity(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return 0;
        using var doc = JsonDocument.Parse(json);
        var row = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement[0] : doc.RootElement;
        return row.TryGetProperty("quantity", out var q) ? q.GetDecimal() : 0;
    }
}

/// <summary>Pure helpers for the Fridge page, kept out of the .razor file so they can be unit tested.</summary>
public static class FridgeView
{
    /// <summary>Category order used across the app (matches the mockups).</summary>
    public static readonly string[] Categories = ["Meat and fish", "Produce", "Pantry", "Dairy and eggs"];

    public static IReadOnlyList<FridgeRow> Join(
        IEnumerable<FridgeItem> items, IReadOnlyDictionary<long, Ingredient> ingredients, IReadOnlyDictionary<Guid, string> memberNames) =>
        items
            .Where(i => ingredients.ContainsKey(i.IngredientId))
            .Select(i => new FridgeRow(
                ingredients[i.IngredientId],
                i.Quantity,
                i.IsStaple,
                i.UpdatedAt,
                i.UpdatedBy is { } by && memberNames.TryGetValue(by, out var name) ? name : null))
            .OrderByDescending(r => r.UpdatedAt)
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>Chips: categories that have something in them, in the standard order, then any others.</summary>
    public static IReadOnlyList<CategoryCount> CategoryCounts(IEnumerable<FridgeRow> rows) =>
        rows.GroupBy(r => r.Category)
            .Select(g => new CategoryCount(g.Key, g.Count()))
            .OrderBy(c => Array.IndexOf(Categories, c.Category) is var i && i >= 0 ? i : int.MaxValue)
            .ThenBy(c => c.Category)
            .ToList();

    /// <summary>Rows in a category (null = all) whose name contains every word of the search.</summary>
    public static IReadOnlyList<FridgeRow> Filter(IEnumerable<FridgeRow> rows, string? category, string? search)
    {
        var words = SearchTerm.Clean(search).ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return rows
            .Where(r => category is null || r.Category == category)
            .Where(r => words.All(w => r.Name.Contains(w, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    /// <summary>What to store in fridge_items.is_staple: null when it matches the ingredient's default.</summary>
    public static bool? StapleOverride(bool staple, Ingredient ingredient) =>
        staple == ingredient.IsStaple ? null : staple;

    /// <summary>"Today", "Yesterday", "Nov 28" (Philippine time) for the Updated column.</summary>
    public static string UpdatedLabel(DateTimeOffset updatedAt, DateTimeOffset now)
    {
        var day = PhTime.ToManila(updatedAt).Date;
        var today = PhTime.ToManila(now).Date;
        if (day == today) return "Today";
        if (day == today.AddDays(-1)) return "Yesterday";
        return PhTime.ShortDate(updatedAt, now);
    }

    /// <summary>"24 ingredients · updated by Ben today, 11:20 AM" under the page title.</summary>
    public static string Summary(IReadOnlyCollection<FridgeRow> rows, DateTimeOffset now)
    {
        var count = rows.Count == 1 ? "1 ingredient" : $"{rows.Count} ingredients";
        var latest = rows.MaxBy(r => r.UpdatedAt);
        if (latest is null) return count;

        var who = latest.UpdatedByName is { Length: > 0 } name ? $" by {FirstName(name)}" : "";
        var when = UpdatedLabel(latest.UpdatedAt, now) switch
        {
            "Today" => $"today, {PhTime.ToManila(latest.UpdatedAt).ToString("h:mm tt", CultureInfo.InvariantCulture)}",
            "Yesterday" => "yesterday",
            var date => $"on {date}",
        };
        return $"{count} · updated{who} {when}";
    }

    private static string FirstName(string name) =>
        name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? name;
}
