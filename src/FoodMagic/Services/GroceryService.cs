using System.Globalization;
using FoodMagic.Models;
using static Supabase.Postgrest.Constants;

namespace FoodMagic.Services;

/// <summary>What the plan page shows.</summary>
public sealed record GroceryPlan(
    IReadOnlyList<DishEstimate> Dishes,
    int HiddenByLeaveOut,
    string? SpoonacularNotice,
    IReadOnlyDictionary<long, FridgeRow> Fridge,
    IReadOnlyDictionary<long, EffectivePrice> Prices);

/// <summary>A ticket with what the Tickets and Ticket detail pages need.</summary>
public sealed record TicketSummary(
    GroceryTicket Ticket,
    IReadOnlyList<GroceryTicketDish> Dishes,
    IReadOnlyList<GroceryTicketItem> Items,
    string? MadeBy,
    string? CheckedInBy)
{
    public IEnumerable<GroceryTicketItem> Included => Items.Where(i => i.Included);
    public decimal Planned => Included.Sum(i => i.PricePhp);
    public decimal Spent => Included.Sum(GroceryMath.SpentFor);
    public int Bought => Included.Count(i => i.Status == "bought");
    public int Handled => Included.Count(i => i.Status != "pending");
    public bool IsArchived => Ticket.Status == "archived";
}

/// <summary>
/// The Grocery pages: estimate dishes for the plan, build the shopping list, save it as a ticket,
/// and read tickets back. Business rules live in GroceryMath (unit tested); this class loads and saves.
/// </summary>
public sealed class GroceryService(
    CurrentUser currentUser,
    HouseholdService households,
    RecipeService recipes,
    PriceService prices,
    IngredientCatalog catalog)
{
    public async Task<GroceryPlan> GetPlanAsync(IReadOnlyCollection<string> mealTypes, int people, IReadOnlySet<long> leaveOut,
        IReadOnlyCollection<RecipeKey> alsoInclude, CancellationToken ct = default)
    {
        var (candidates, hidden, notice) = await recipes.GetCandidatesAsync(mealTypes, leaveOut, ct);

        // Dishes asked for by link ("Add missing to grocery", "Reuse this list") show even if their meal type isn't ticked.
        foreach (var key in alsoInclude.Where(k => candidates.All(c => c.Key != k)))
        {
            try
            {
                if (await recipes.GetAsync(key, ct) is { } extra) candidates.Insert(0, extra);
            }
            catch (SpoonacularUnavailableException)
            {
                notice ??= "The online recipe library isn't answering.";
            }
        }

        var fridge = await recipes.GetFridgeAsync();
        var priceList = await prices.GetEffectiveAsync();
        var estimates = candidates
            .Select(r => GroceryMath.Estimate(r, people, fridge, priceList))
            .OrderBy(e => alsoInclude.Contains(e.Recipe.Key) ? 0 : 1)
            .ThenBy(e => e.Recipe.Source)
            .ThenBy(e => e.Cost)
            .ThenBy(e => e.Recipe.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new GroceryPlan(estimates, hidden, notice, fridge, priceList);
    }

    /// <summary>The shopping list for the chosen dishes, from today's fridge and prices.</summary>
    public async Task<(GroceryList List, IReadOnlyList<PlannedDish> Dishes, IReadOnlyDictionary<long, EffectivePrice> Prices)> BuildListAsync(IReadOnlyList<RecipeKey> keys, int people,
        IReadOnlyCollection<string> mealTypes, CancellationToken ct = default)
    {
        var dishes = new List<PlannedDish>();
        foreach (var key in keys.Distinct())
        {
            if (await recipes.GetAsync(key, ct) is { } recipe)
            {
                var meal = recipe.MealTypes.FirstOrDefault(mealTypes.Contains) ?? recipe.MealTypes.FirstOrDefault();
                dishes.Add(new PlannedDish(recipe, people, meal));
            }
        }

        var fridge = await recipes.GetFridgeAsync();
        var priceList = await prices.GetEffectiveAsync();
        return (GroceryMath.Build(dishes, fridge, priceList), dishes, priceList);
    }

    /// <summary>Saves the list as an active ticket (dishes and items together). Returns the ticket id.</summary>
    public async Task<Guid> SaveTicketAsync(string name, decimal budget, int people, IReadOnlyList<PlannedDish> dishes,
        IEnumerable<(GroceryLine Line, bool Included)> lines)
    {
        var client = await currentUser.GetClientAsync();
        var response = await client.Rpc("create_grocery_ticket", new Dictionary<string, object?>
        {
            ["p_ticket"] = new Dictionary<string, object?> { ["name"] = name.Trim(), ["budget"] = budget, ["people"] = people },
            ["p_dishes"] = dishes.Select(d => new Dictionary<string, object?>
            {
                ["source"] = d.Recipe.Source == RecipeSource.Own ? "own" : "spoonacular",
                ["recipe_id"] = d.Recipe.Source == RecipeSource.Own ? d.Recipe.Key.Id : null,
                ["spoonacular_id"] = d.Recipe.Source == RecipeSource.Spoonacular ? d.Recipe.Key.Id : null,
                ["name"] = d.Recipe.Name,
                ["meal_type"] = d.MealType,
                ["people"] = d.People,
            }).ToList(),
            ["p_items"] = lines.Select(x => new Dictionary<string, object?>
            {
                ["ingredient_id"] = x.Line.Ingredient.Id,
                ["quantity_needed"] = x.Line.Quantity,
                ["price_php"] = x.Line.Price,
                ["price_source"] = x.Line.Source switch
                {
                    PriceSource.DtiSrp => "DTI_SRP",
                    PriceSource.DaMarket => "DA_MARKET",
                    PriceSource.Household => "HOUSEHOLD",
                    _ => "NONE",
                },
                ["included"] = x.Included,
            }).ToList(),
        });
        return Guid.Parse((response.Content ?? "").Trim().Trim('"'));
    }

    public async Task<IReadOnlyList<TicketSummary>> GetTicketsAsync()
    {
        var me = await households.GetMeAsync();
        if (me.Household is null) return [];
        var client = await currentUser.GetClientAsync();

        var ticketsTask = client.From<GroceryTicket>()
            .Filter("household_id", Operator.Equals, me.Household.Id.ToString())
            .Order("created_at", Ordering.Descending)
            .Get();
        var dishesTask = client.From<GroceryTicketDish>().Get();     // Row Level Security: only this household's
        var itemsTask = client.From<GroceryTicketItem>().Get();
        var membersTask = households.GetMembersAsync();
        await Task.WhenAll(ticketsTask, dishesTask, itemsTask, membersTask);

        var names = membersTask.Result.ToDictionary(m => m.Id, m => FirstName(m.Name));
        var dishes = dishesTask.Result.Models.GroupBy(d => d.TicketId).ToDictionary(g => g.Key, g => g.OrderBy(d => d.Id).ToList());
        var items = itemsTask.Result.Models.GroupBy(i => i.TicketId).ToDictionary(g => g.Key, g => g.OrderBy(i => i.Id).ToList());
        return ticketsTask.Result.Models.Select(t => new TicketSummary(
            t,
            dishes.GetValueOrDefault(t.Id) ?? [],
            items.GetValueOrDefault(t.Id) ?? [],
            t.CreatedBy is { } c ? names.GetValueOrDefault(c) : null,
            t.CheckedInBy is { } k ? names.GetValueOrDefault(k) : null)).ToList();
    }

    // ---- Cart check-in -----------------------------------------------------------------------------

    /// <summary>"Done shopping": moves an active ticket into the cart. Returns its status afterwards.</summary>
    public async Task<string> StartCheckInAsync(Guid ticketId)
    {
        var client = await currentUser.GetClientAsync();
        var response = await client.Rpc("start_check_in", new Dictionary<string, object?> { ["p_ticket_id"] = ticketId });
        return (response.Content ?? "").Trim().Trim('"');
    }

    /// <summary>
    /// Records bought / not bought items, adds bought amounts to the fridge, and archives the ticket when every
    /// item is handled, all in one database transaction. Returns "in_cart" or "archived".
    /// </summary>
    public async Task<string> CheckInAsync(Guid ticketId, IEnumerable<(long ItemId, string Status, decimal? Amount)> items)
    {
        var client = await currentUser.GetClientAsync();
        var response = await client.Rpc("check_in_items", new Dictionary<string, object?>
        {
            ["p_ticket_id"] = ticketId,
            ["p_items"] = items.Select(i => new Dictionary<string, object?>
            {
                ["item_id"] = i.ItemId,
                ["status"] = i.Status,
                ["quantity_bought"] = i.Amount,
            }).ToList(),
        });
        return (response.Content ?? "").Trim().Trim('"');
    }

    /// <summary>
    /// Photos for the dishes on these tickets, by recipe. Photos are a nice-to-have: if loading them fails,
    /// this returns none and the pages show their coloured blocks.
    /// </summary>
    public async Task<IReadOnlyDictionary<RecipeKey, string>> GetDishPhotosAsync(IEnumerable<TicketSummary> tickets)
    {
        try
        {
            return await recipes.GetPhotoUrlsAsync(tickets.SelectMany(t => t.Dishes).Select(d => d.Key).OfType<RecipeKey>());
        }
        catch (Exception e) when (e is not SessionExpiredException)
        {
            return new Dictionary<RecipeKey, string>();
        }
    }

    /// <summary>
    /// Puts the household's new price on one item of a saved ticket (amount re-rounded to its packs, cost,
    /// source). Row Level Security only lets the ticket's own household change it. Returns the updated item.
    /// </summary>
    public async Task<GroceryTicketItem> RepriceItemAsync(GroceryTicketItem item, EffectivePrice price)
    {
        var (quantity, cost) = GroceryMath.Reprice(item, price);
        var client = await currentUser.GetClientAsync();
        await client.From<GroceryTicketItem>()
            .Filter("id", Operator.Equals, item.Id.ToString(CultureInfo.InvariantCulture))
            .Set(i => i.QuantityNeeded, quantity)
            .Set(i => i.PricePhp, cost)
            .Set(i => i.PriceSource, price.SourceCode)
            .Update(new Supabase.Postgrest.QueryOptions { Returning = Supabase.Postgrest.QueryOptions.ReturnType.Minimal });

        item.QuantityNeeded = quantity;
        item.PricePhp = cost;
        item.PriceSource = price.SourceCode;
        return item;
    }

    public async Task<TicketSummary?> GetTicketAsync(Guid id) =>
        (await GetTicketsAsync()).FirstOrDefault(t => t.Ticket.Id == id);

    public async Task<IReadOnlyDictionary<long, Ingredient>> GetIngredientsAsync() =>
        (await catalog.GetAllAsync(await currentUser.GetClientAsync(), (await households.GetMeAsync()).Household?.Id)).ToDictionary(i => i.Id);

    private static string FirstName(string name) =>
        name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? name;
}

/// <summary>Reading plan choices from and writing them to the address bar, so plan → list → back keeps them.</summary>
public static class GroceryQuery
{
    public static IReadOnlyList<RecipeKey> ParseKeys(string? text) =>
        (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(RecipeKey.Parse).Where(k => k is not null).Select(k => k!.Value).Distinct().ToList();

    public static IReadOnlyList<string> ParseMeals(string? text) =>
        (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(RecipeService.MealTypes.Contains).Distinct().ToList();

    public static IReadOnlySet<long> ParseIds(string? text) =>
        (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0)
            .Where(v => v > 0).ToHashSet();

    public static string Build(decimal budget, int people, IEnumerable<string> meals, IEnumerable<RecipeKey> dishes, IEnumerable<long> leaveOut) =>
        $"budget={decimal.Round(budget, 2).ToString(CultureInfo.InvariantCulture)}&people={people}" +
        $"&meals={string.Join(',', meals)}&dishes={string.Join(',', dishes)}&out={string.Join(',', leaveOut)}";
}
