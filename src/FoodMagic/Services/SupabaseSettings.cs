namespace FoodMagic.Services;

/// <summary>Bound from the "Supabase" config section (appsettings.Development.json or user secrets).</summary>
public sealed class SupabaseSettings
{
    public string Url { get; set; } = "";
    public string Key { get; set; } = "";

    /// <summary>
    /// Secret (service role) key, server only. Used for writing the shared recipes_cache table.
    /// Optional: without it, fetched Spoonacular recipes are cached in memory only.
    /// </summary>
    public string ServiceKey { get; set; } = "";
}

/// <summary>Bound from the "Spoonacular" config section.</summary>
public sealed class SpoonacularSettings
{
    public string ApiKey { get; set; } = "";
    public string BaseUrl { get; set; } = "https://api.spoonacular.com/";
}
