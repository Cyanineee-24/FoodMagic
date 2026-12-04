using System.Globalization;
using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace FoodMagic.Models;

[Table("recipes")]
public sealed class Recipe : BaseModel
{
    [PrimaryKey("id", false)] public long Id { get; set; }
    [Column("household_id")] public Guid? HouseholdId { get; set; }
    [Column("name")] public string Name { get; set; } = "";
    [Column("tagline")] public string? Tagline { get; set; }
    [Column("meal_types")] public List<string> MealTypes { get; set; } = [];
    [Column("servings")] public int Servings { get; set; }
    [Column("prep_minutes")] public int? PrepMinutes { get; set; }
    [Column("cook_minutes")] public int? CookMinutes { get; set; }
    [Column("difficulty")] public string? Difficulty { get; set; }
    [Column("method")] public List<string> Method { get; set; } = [];
    [Column("photo_path")] public string? PhotoPath { get; set; }
    /// <summary>Photo URL: /images/recipes/{slug}.jpg for built-in recipes, a recipe-images public URL for uploads (011).</summary>
    [Column("image_url")] public string? ImageUrl { get; set; }
    [Column("created_by")] public Guid? CreatedBy { get; set; }
}

[Table("recipe_ingredients")]
public sealed class RecipeIngredient : BaseModel
{
    [PrimaryKey("recipe_id", true)] public long RecipeId { get; set; }
    [PrimaryKey("ingredient_id", true)] public long IngredientId { get; set; }
    [Column("quantity")] public decimal Quantity { get; set; }
}

public enum RecipeSource
{
    /// <summary>Our recipes: built-in Filipino recipes and the household's own.</summary>
    Own,
    Spoonacular,
}

/// <summary>Identifies a recipe in URLs: "own-12" or "sp-715538".</summary>
public readonly record struct RecipeKey(RecipeSource Source, long Id)
{
    public override string ToString() =>
        (Source == RecipeSource.Own ? "own-" : "sp-") + Id.ToString(CultureInfo.InvariantCulture);

    public static RecipeKey? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var parts = text.Trim().ToLowerInvariant().Split('-', 2);
        if (parts.Length != 2 || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
        {
            return null;
        }

        return parts[0] switch
        {
            "own" => new RecipeKey(RecipeSource.Own, id),
            "sp" => new RecipeKey(RecipeSource.Spoonacular, id),
            _ => null,
        };
    }
}

/// <summary>
/// One ingredient line of a recipe. Ingredient is null when a Spoonacular ingredient doesn't match
/// anything in our list; Quantity is null when its amount couldn't be converted to a base unit.
/// Quantity is for the recipe's own servings (scale it with RecipeMath).
/// </summary>
public sealed record RecipeLine(Ingredient? Ingredient, string Name, decimal? Quantity, string? Original = null);

/// <summary>A recipe from either source, in one shape for the Cook and Recipe pages.</summary>
public sealed record RecipeDetail
{
    public required RecipeKey Key { get; init; }
    public required string Name { get; init; }
    public string? Tagline { get; init; }
    public IReadOnlyList<string> MealTypes { get; init; } = [];
    public int Servings { get; init; } = 1;
    public int? PrepMinutes { get; init; }
    public int? CookMinutes { get; init; }
    public int? ReadyInMinutes { get; init; }
    public string? Difficulty { get; init; }
    public IReadOnlyList<string> Method { get; init; } = [];
    public string? PhotoUrl { get; init; }
    public IReadOnlyList<RecipeLine> Lines { get; init; } = [];

    /// <summary>True for recipes a household added themselves (not built in, not Spoonacular).</summary>
    public bool IsHouseholdRecipe { get; init; }
    public string? SourceName { get; init; }
    public string? SourceUrl { get; init; }

    public RecipeSource Source => Key.Source;

    /// <summary>"Our recipes" or "Spoonacular", for the badge on cards.</summary>
    public string SourceLabel => Source == RecipeSource.Spoonacular ? "Spoonacular" : "Our recipes";
}
