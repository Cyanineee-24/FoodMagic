using FoodMagic.Models;
using static Supabase.Postgrest.Constants;

namespace FoodMagic.Services;

/// <summary>
/// The shared ingredient list (about 150 rows, the same for everyone). Loaded once and kept for
/// 10 minutes, so searching it is instant and needs no database call per keystroke.
/// </summary>
public sealed class IngredientCatalog(TimeProvider clock, ILogger<IngredientCatalog> logger)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    private readonly SemaphoreSlim gate = new(1, 1);
    private IReadOnlyList<Ingredient>? all;
    private Dictionary<long, Ingredient> byId = [];
    private DateTimeOffset loadedAt;

    /// <summary>All ingredients, by name. Uses the given (signed-in) client to load them when the cache is cold.</summary>
    public async Task<IReadOnlyList<Ingredient>> GetAllAsync(Supabase.Client client)
    {
        if (all is not null && clock.GetUtcNow() - loadedAt < Lifetime) return all;

        await gate.WaitAsync();
        try
        {
            if (all is not null && clock.GetUtcNow() - loadedAt < Lifetime) return all;

            var unitsTask = LoadUnitsAsync(client);
            var result = await client.From<Ingredient>().Order("name", Ordering.Ascending).Get();
            var units = await unitsTask;
            foreach (var ingredient in result.Models)
            {
                if (units is not null) ingredient.Units = units.GetValueOrDefault(ingredient.Id) ?? [];
            }
            all = result.Models;
            byId = all.ToDictionary(i => i.Id);
            loadedAt = clock.GetUtcNow();
            return all;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// The extra units per ingredient (ingredient_units). Null if the table can't be read (e.g. migration 010
    /// not run yet): ingredients then fall back to kg/L and their display unit, so the app keeps working.
    /// </summary>
    private async Task<Dictionary<long, IReadOnlyList<UnitOption>>?> LoadUnitsAsync(Supabase.Client client)
    {
        try
        {
            var rows = await client.From<IngredientUnitRow>().Get();
            return rows.Models
                .GroupBy(r => r.IngredientId)
                .ToDictionary(g => g.Key, g => (IReadOnlyList<UnitOption>)g.Select(r => new UnitOption(r.UnitName, r.ToBaseFactor)).ToList());
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Could not load ingredient units; using the default kg/L units");
            return null;
        }
    }

    public async Task<Ingredient?> FindAsync(Supabase.Client client, long id)
    {
        await GetAllAsync(client);
        return byId.GetValueOrDefault(id);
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
