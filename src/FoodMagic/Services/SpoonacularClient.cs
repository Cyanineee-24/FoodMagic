using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace FoodMagic.Services;

/// <summary>Spoonacular didn't answer, or today's free points are used up. Callers fall back to our recipes.</summary>
public sealed class SpoonacularUnavailableException(string message, Exception? inner = null) : Exception(message, inner)
{
    public bool QuotaReached { get; init; }
}

/// <summary>A Cook search: meal type, what's in the fridge, and what to leave out.</summary>
public sealed record SpoonacularSearch(string MealType, IReadOnlyList<string> IncludeIngredients, IReadOnlyList<string> Exclude, string? Query, int Number = 10);

/// <summary>
/// Calls Spoonacular from the server only (the key never reaches the browser). The free plan has a small
/// daily allowance, so search results are kept in memory for 12 hours and every recipe goes into
/// recipes_cache (see RecipeCache) and is reused from there.
/// </summary>
public sealed class SpoonacularClient(HttpClient http, IOptions<SpoonacularSettings> options, IMemoryCache memory, ILogger<SpoonacularClient> logger)
{
    private static readonly TimeSpan SearchLifetime = TimeSpan.FromHours(12);
    private readonly SpoonacularSettings settings = options.Value;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(settings.ApiKey) && !settings.ApiKey.StartsWith("YOUR-", StringComparison.Ordinal);

    /// <summary>complexSearch with full recipe information, so no second call is needed per recipe. Returns raw recipe JSON.</summary>
    public async Task<IReadOnlyList<JsonElement>> SearchAsync(SpoonacularSearch search, CancellationToken ct = default)
    {
        var query = new Dictionary<string, string?>
        {
            ["type"] = SpoonacularMapper.TypeFor(search.MealType),
            ["includeIngredients"] = Join(search.IncludeIngredients),
            ["excludeIngredients"] = Join(search.Exclude),
            ["query"] = string.IsNullOrWhiteSpace(search.Query) ? null : search.Query.Trim(),
            ["sort"] = search.IncludeIngredients.Count > 0 ? "max-used-ingredients" : "popularity",
            ["fillIngredients"] = "true",
            ["addRecipeInformation"] = "true",
            ["addRecipeInstructions"] = "true",
            ["instructionsRequired"] = "true",
            ["number"] = Math.Clamp(search.Number, 1, 20).ToString(System.Globalization.CultureInfo.InvariantCulture),
        };

        var cacheKey = "sp-search:" + string.Join("&", query.Where(kv => kv.Value is not null).Select(kv => $"{kv.Key}={kv.Value}"));
        if (memory.TryGetValue(cacheKey, out IReadOnlyList<JsonElement>? cached) && cached is not null) return cached;

        using var doc = await GetJsonAsync("recipes/complexSearch", query, ct);
        var results = doc.RootElement.TryGetProperty("results", out var r) && r.ValueKind == JsonValueKind.Array
            ? r.EnumerateArray().Select(e => e.Clone()).ToList()
            : [];
        memory.Set(cacheKey, (IReadOnlyList<JsonElement>)results, SearchLifetime);
        return results;
    }

    /// <summary>One recipe with its ingredients and steps. Returns raw recipe JSON.</summary>
    public async Task<JsonElement> GetRecipeAsync(long id, CancellationToken ct = default)
    {
        using var doc = await GetJsonAsync($"recipes/{id}/information", new Dictionary<string, string?> { ["includeNutrition"] = "false" }, ct);
        return doc.RootElement.Clone();
    }

    private async Task<JsonDocument> GetJsonAsync(string path, Dictionary<string, string?> query, CancellationToken ct)
    {
        if (!IsConfigured) throw new SpoonacularUnavailableException("No Spoonacular key is set.");

        var qs = string.Join("&", query.Where(kv => !string.IsNullOrEmpty(kv.Value))
            .Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value!)}"));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{path}?{qs}");
        request.Headers.Add("x-api-key", settings.ApiKey); // header, so the key never appears in logged URLs

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            throw new SpoonacularUnavailableException("Spoonacular didn't answer.", e);
        }

        using (response)
        {
            if (response.Headers.TryGetValues("X-API-Quota-Left", out var left))
            {
                logger.LogInformation("Spoonacular {Path}: {Left} points left today", path, left.FirstOrDefault());
            }

            if (response.StatusCode == HttpStatusCode.PaymentRequired || (int)response.StatusCode == 429)
            {
                throw new SpoonacularUnavailableException("Today's Spoonacular limit was reached.") { QuotaReached = true };
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new SpoonacularUnavailableException($"Spoonacular answered {(int)response.StatusCode}.");
            }

            var stream = await response.Content.ReadAsStreamAsync(ct);
            return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        }
    }

    private static string? Join(IReadOnlyList<string> items) =>
        items.Count == 0 ? null : string.Join(",", items.Select(i => i.Replace(",", " ")).Distinct(StringComparer.OrdinalIgnoreCase));
}
