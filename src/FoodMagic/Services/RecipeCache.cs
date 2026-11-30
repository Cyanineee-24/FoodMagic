using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;
using static Supabase.Postgrest.Constants;

namespace FoodMagic.Services;

[Table("recipes_cache")]
public sealed class CachedRecipe : BaseModel
{
    [PrimaryKey("spoonacular_id", true)] public int SpoonacularId { get; set; }
    [Column("data")] public JsonElement Data { get; set; }
    [Column("fetched_at")] public DateTimeOffset FetchedAt { get; set; }
}

/// <summary>
/// Every Spoonacular recipe we fetch is stored in recipes_cache (shared by all households) and reused,
/// to save the small daily allowance. Reading uses the signed-in user's client (the table is readable
/// by any logged-in user); writing uses the server's secret key. Without the secret key, recipes are
/// kept in memory only. A memory copy sits in front of the table either way.
/// </summary>
public sealed class RecipeCache(SupabaseFactory factory, IMemoryCache memory, ILogger<RecipeCache> logger)
{
    private static readonly TimeSpan MemoryLifetime = TimeSpan.FromHours(6);
    private static readonly TimeSpan StaleAfter = TimeSpan.FromDays(30);
    private bool warnedNoServiceKey;

    public async Task<JsonElement?> GetAsync(Supabase.Client userClient, long spoonacularId)
    {
        if (memory.TryGetValue(Key(spoonacularId), out JsonElement hit)) return hit;

        try
        {
            var rows = await userClient.From<CachedRecipe>()
                .Filter("spoonacular_id", Operator.Equals, spoonacularId.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Get();
            if (rows.Models.FirstOrDefault() is { } row && DateTimeOffset.UtcNow - row.FetchedAt < StaleAfter)
            {
                memory.Set(Key(spoonacularId), row.Data, MemoryLifetime);
                return row.Data;
            }
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Reading recipes_cache failed; fetching from Spoonacular instead");
        }

        return null;
    }

    /// <summary>Stores recipes (from a search or a single fetch). Never throws: caching must not break a page.</summary>
    public async Task SaveAsync(IEnumerable<JsonElement> recipes)
    {
        var list = recipes.Where(r => r.TryGetProperty("id", out _)).ToList();
        foreach (var r in list)
        {
            memory.Set(Key(r.GetProperty("id").GetInt64()), r, MemoryLifetime);
        }

        var service = factory.CreateService();
        if (service is null)
        {
            if (!warnedNoServiceKey)
            {
                logger.LogWarning("Supabase:ServiceKey is not set, so Spoonacular recipes are cached in memory only.");
                warnedNoServiceKey = true;
            }
            return;
        }

        try
        {
            var rows = list.Select(r => new CachedRecipe
            {
                SpoonacularId = r.GetProperty("id").GetInt32(),
                Data = r,
                FetchedAt = DateTimeOffset.UtcNow,
            }).ToList();
            if (rows.Count > 0)
            {
                await service.From<CachedRecipe>().Upsert(rows, new Supabase.Postgrest.QueryOptions { Returning = Supabase.Postgrest.QueryOptions.ReturnType.Minimal });
            }
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Writing recipes_cache failed; the recipes stay cached in memory");
        }
    }

    private static string Key(long id) => $"sp-recipe:{id}";
}
