using FoodMagic.Models;
using static Supabase.Postgrest.Constants;

namespace FoodMagic.Services;

/// <summary>
/// The ingredient list: about 170 built-in ingredients (the same for everyone) plus any a household added
/// itself. Built-ins are cached once for the whole app; each household's own are cached separately per
/// household, so one household never sees another's. Both are kept for 10 minutes, so searching is instant.
/// </summary>
public sealed class IngredientCatalog(TimeProvider clock, ILogger<IngredientCatalog> logger)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    private readonly SemaphoreSlim gate = new(1, 1);
    private IReadOnlyList<Ingredient>? builtIns;
    private Dictionary<long, UnitList>? units;
    private DateTimeOffset loadedAt;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, (IReadOnlyList<Ingredient> List, DateTimeOffset At)> households = new();

    private sealed record UnitList(IReadOnlyList<UnitOption> Units);

    /// <summary>
    /// Built-in ingredients plus the household's own (if a household is given), by name. Uses the given
    /// signed-in client, so Row Level Security applies to what is loaded.
    /// </summary>
    public async Task<IReadOnlyList<Ingredient>> GetAllAsync(Supabase.Client client, Guid? householdId)
    {
        var shared = await GetBuiltInsAsync(client);
        if (householdId is not { } hid) return shared;

        var own = await GetHouseholdOwnAsync(client, hid);
        if (own.Count == 0) return shared;
        return shared.Concat(own).OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Forget a household's own ingredients, so the next load includes one just added.</summary>
    public void Invalidate(Guid householdId) => households.TryRemove(householdId, out _);

    private async Task<IReadOnlyList<Ingredient>> GetBuiltInsAsync(Supabase.Client client)
    {
        if (builtIns is not null && clock.GetUtcNow() - loadedAt < Lifetime) return builtIns;

        await gate.WaitAsync();
        try
        {
            if (builtIns is not null && clock.GetUtcNow() - loadedAt < Lifetime) return builtIns;

            var unitsTask = LoadUnitsAsync(client);
            var result = await client.From<Ingredient>().Order("name", Ordering.Ascending).Get();
            units = await unitsTask;
            // Row Level Security also returns this user's household ingredients; only built-ins are shared.
            var list = result.Models.Where(i => i.HouseholdId is null).ToList();
            foreach (var ingredient in list) ApplyUnits(ingredient);
            builtIns = list;
            loadedAt = clock.GetUtcNow();
            return builtIns;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<IReadOnlyList<Ingredient>> GetHouseholdOwnAsync(Supabase.Client client, Guid householdId)
    {
        if (households.TryGetValue(householdId, out var hit) && clock.GetUtcNow() - hit.At < Lifetime) return hit.List;

        try
        {
            var result = await client.From<Ingredient>()
                .Filter("household_id", Operator.Equals, householdId.ToString())
                .Order("name", Ordering.Ascending)
                .Get();
            var list = result.Models.Where(i => i.HouseholdId == householdId).ToList();
            foreach (var ingredient in list) ApplyUnits(ingredient);
            households[householdId] = (list, clock.GetUtcNow());
            return list;
        }
        catch (Exception e)
        {
            // e.g. migration 014 not run yet (no household_id column): built-ins only.
            logger.LogDebug(e, "Could not load household ingredients");
            return [];
        }
    }

    // Ingredients with rows in ingredient_units get exactly those; others (and household ones) fall back
    // to kg / L and their display unit in UnitService.
    private void ApplyUnits(Ingredient ingredient)
    {
        if (units is not null && units.TryGetValue(ingredient.Id, out var list)) ingredient.Units = list.Units;
    }

    /// <summary>
    /// The extra units per ingredient (ingredient_units). Null if the table can't be read (e.g. migration 010
    /// not run yet): ingredients then fall back to kg/L and their display unit, so the app keeps working.
    /// </summary>
    private async Task<Dictionary<long, UnitList>?> LoadUnitsAsync(Supabase.Client client)
    {
        try
        {
            var rows = await client.From<IngredientUnitRow>().Get();
            return rows.Models
                .GroupBy(r => r.IngredientId)
                .ToDictionary(g => g.Key, g => new UnitList(g.Select(r => new UnitOption(r.UnitName, r.ToBaseFactor)).ToList()));
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Could not load ingredient units; using the default kg/L units");
            return null;
        }
    }

    /// <summary>
    /// Ingredients whose name contains every word typed, best matches first: names that start with the
    /// text, then a word that starts with it, then anywhere. "kang" finds Kangkong; "bok" finds Pechay (bok choy).
    /// </summary>
    public static IReadOnlyList<Ingredient> Search(IEnumerable<Ingredient> ingredients, string? text, int limit = 8)
    {
        var term = SearchTerm.Clean(text).ToLowerInvariant();
        if (term.Length == 0) return [];
        var words = term.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        return ingredients
            .Select(i => (Ingredient: i, Name: i.Name.ToLowerInvariant()))
            .Where(x => words.All(w => x.Name.Contains(w, StringComparison.Ordinal)))
            .OrderBy(x => x.Name.StartsWith(term, StringComparison.Ordinal) ? 0
                : WordStarts(x.Name, words[0]) ? 1
                : 2)
            .ThenBy(x => x.Name.Length)
            .ThenBy(x => x.Name, StringComparer.Ordinal)
            .Take(limit)
            .Select(x => x.Ingredient)
            .ToList();
    }

    private static bool WordStarts(string name, string word) =>
        name.Split([' ', '(', ')', ',', '-', '\''], StringSplitOptions.RemoveEmptyEntries)
            .Any(part => part.StartsWith(word, StringComparison.Ordinal));
}
