using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace FoodMagic.Models;

// C# records of the tables in supabase/migrations/001_init.sql that Phase 1 uses.

[Table("households")]
public sealed class Household : BaseModel
{
    [PrimaryKey("id", false)] public Guid Id { get; set; }
    [Column("name")] public string Name { get; set; } = "";
    [Column("invite_code")] public string InviteCode { get; set; } = "";
    [Column("created_at")] public DateTimeOffset CreatedAt { get; set; }
}

[Table("profiles")]
public sealed class Profile : BaseModel
{
    [PrimaryKey("id", true)] public Guid Id { get; set; }
    [Column("household_id")] public Guid? HouseholdId { get; set; }
    [Column("name")] public string Name { get; set; } = "";
    [Column("created_at", ignoreOnInsert: true, ignoreOnUpdate: true)] public DateTimeOffset CreatedAt { get; set; }
}

[Table("ingredients")]
public sealed class Ingredient : BaseModel
{
    [PrimaryKey("id", false)] public long Id { get; set; }
    [Column("name")] public string Name { get; set; } = "";
    [Column("category")] public string Category { get; set; } = "Other";
    [Column("base_unit")] public string BaseUnit { get; set; } = "g";
    [Column("spoonacular_id")] public int? SpoonacularId { get; set; }
    [Column("is_staple")] public bool IsStaple { get; set; }
    [Column("display_unit")] public string? DisplayUnit { get; set; }
    [Column("grams_per_display_unit")] public decimal? GramsPerDisplayUnit { get; set; }
    /// <summary>Null for built-in ingredients; set for one a household added itself (only that household sees it).</summary>
    [Column("household_id")] public Guid? HouseholdId { get; set; }

    public bool IsHouseholdOwn => HouseholdId is not null;

    /// <summary>
    /// Extra units this ingredient can be entered in (from ingredient_units), not counting the base unit.
    /// Filled in by IngredientCatalog; null when not loaded, and UnitService then falls back to kg/L and the display unit.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore] public IReadOnlyList<UnitOption>? Units { get; set; }
}

/// <summary>One row of ingredient_units: "1 head of garlic = 40 g".</summary>
[Table("ingredient_units")]
public sealed class IngredientUnitRow : BaseModel
{
    [PrimaryKey("ingredient_id", true)] public long IngredientId { get; set; }
    [PrimaryKey("unit_name", true)] public string UnitName { get; set; } = "";
    [Column("to_base_factor")] public decimal ToBaseFactor { get; set; }
}

[Table("user_dislikes")]
public sealed class UserDislike : BaseModel
{
    [PrimaryKey("user_id", true)] public Guid UserId { get; set; }
    [PrimaryKey("ingredient_id", true)] public long IngredientId { get; set; }
}

[Table("fridge_items")]
public sealed class FridgeItem : BaseModel
{
    [PrimaryKey("household_id", true)] public Guid HouseholdId { get; set; }
    [PrimaryKey("ingredient_id", true)] public long IngredientId { get; set; }
    [Column("quantity")] public decimal Quantity { get; set; }
    [Column("is_staple")] public bool? IsStaple { get; set; }
    [Column("updated_by")] public Guid? UpdatedBy { get; set; }
    [Column("updated_at")] public DateTimeOffset UpdatedAt { get; set; }
}
