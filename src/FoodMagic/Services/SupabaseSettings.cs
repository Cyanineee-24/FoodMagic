namespace FoodMagic.Services;

/// <summary>Bound from the "Supabase" config section (appsettings.Development.json or user secrets).</summary>
public sealed class SupabaseSettings
{
    public string Url { get; set; } = "";
    public string Key { get; set; } = "";
}
