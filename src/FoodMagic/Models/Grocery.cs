using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace FoodMagic.Models;

[Table("prices")]
public sealed class DefaultPrice : BaseModel
{
    [PrimaryKey("ingredient_id", true)] public long IngredientId { get; set; }
    [Column("price_php")] public decimal PricePhp { get; set; }
    [Column("per_quantity")] public decimal PerQuantity { get; set; }
    [Column("per_label")] public string PerLabel { get; set; } = "";
    [Column("source")] public string Source { get; set; } = "";
    [Column("as_of")] public DateTime AsOf { get; set; }
}

[Table("household_prices")]
public sealed class HouseholdPrice : BaseModel
{
    [PrimaryKey("household_id", true)] public Guid HouseholdId { get; set; }
    [PrimaryKey("ingredient_id", true)] public long IngredientId { get; set; }
    [Column("price_php")] public decimal PricePhp { get; set; }
    [Column("per_quantity")] public decimal PerQuantity { get; set; }
    [Column("updated_by")] public Guid? UpdatedBy { get; set; }
    [Column("updated_at")] public DateTimeOffset UpdatedAt { get; set; }
}

[Table("grocery_tickets")]
public sealed class GroceryTicket : BaseModel
{
    [PrimaryKey("id", false)] public Guid Id { get; set; }
    [Column("household_id")] public Guid HouseholdId { get; set; }
    [Column("name")] public string Name { get; set; } = "";
    [Column("budget")] public decimal Budget { get; set; }
    [Column("people")] public int People { get; set; }
    [Column("status")] public string Status { get; set; } = "active";
    [Column("created_by")] public Guid? CreatedBy { get; set; }
    [Column("created_at")] public DateTimeOffset CreatedAt { get; set; }
    [Column("checked_in_by")] public Guid? CheckedInBy { get; set; }
    [Column("archived_at")] public DateTimeOffset? ArchivedAt { get; set; }
}

[Table("grocery_ticket_dishes")]
public sealed class GroceryTicketDish : BaseModel
{
    [PrimaryKey("id", false)] public long Id { get; set; }
    [Column("ticket_id")] public Guid TicketId { get; set; }
    [Column("source")] public string Source { get; set; } = "own";
    [Column("recipe_id")] public long? RecipeId { get; set; }
    [Column("spoonacular_id")] public long? SpoonacularId { get; set; }
    [Column("name")] public string Name { get; set; } = "";
    [Column("meal_type")] public string? MealType { get; set; }
    [Column("people")] public int People { get; set; }

    public RecipeKey? Key => Source == "spoonacular"
        ? SpoonacularId is { } s ? new RecipeKey(RecipeSource.Spoonacular, s) : null
        : RecipeId is { } r ? new RecipeKey(RecipeSource.Own, r) : null;
}

[Table("grocery_ticket_items")]
public sealed class GroceryTicketItem : BaseModel
{
    [PrimaryKey("id", false)] public long Id { get; set; }
    [Column("ticket_id")] public Guid TicketId { get; set; }
    [Column("ingredient_id")] public long IngredientId { get; set; }
    [Column("quantity_needed")] public decimal QuantityNeeded { get; set; }
    [Column("quantity_bought")] public decimal? QuantityBought { get; set; }
    [Column("price_php")] public decimal PricePhp { get; set; }
    [Column("price_source")] public string PriceSource { get; set; } = "";
    [Column("included")] public bool Included { get; set; } = true;
    [Column("status")] public string Status { get; set; } = "pending";
}

public enum PriceSource
{
    None,
    DtiSrp,
    DaMarket,
    Household,
}

/// <summary>
/// The price used for an ingredient: the household's own if set, else the default.
/// PerQuantity is in the ingredient's base unit (1000 for "1 kg", 155 for a "155 g can").
/// </summary>
public sealed record EffectivePrice(
    long IngredientId,
    decimal PricePhp,
    decimal PerQuantity,
    string PerLabel,
    PriceSource Source,
    DefaultPrice? Default,
    string? SetBy = null)
{
    /// <summary>The value stored in grocery_ticket_items.price_source.</summary>
    public string SourceCode => Source switch
    {
        PriceSource.DtiSrp => "DTI_SRP",
        PriceSource.DaMarket => "DA_MARKET",
        PriceSource.Household => "HOUSEHOLD",
        _ => "NONE",
    };

    public static PriceSource ParseSource(string? code) => code switch
    {
        "DTI_SRP" => PriceSource.DtiSrp,
        "DA_MARKET" => PriceSource.DaMarket,
        "HOUSEHOLD" => PriceSource.Household,
        _ => PriceSource.None,
    };
}

/// <summary>One line of a shopping list: what to buy and what it costs.</summary>
public sealed record GroceryLine(
    Ingredient Ingredient,
    decimal Quantity,
    decimal Price,
    PriceSource Source,
    string FirstDish,
    IReadOnlyList<string> AlsoFor,
    bool AmountEstimated = false,
    decimal? Needed = null)
{
    /// <summary>The amount to buy before rounding up to whole packs (what a new price is worked out from).</summary>
    public decimal ToBuy => Needed ?? Quantity;
}

/// <summary>A dish heading on the shopping list, with its lines and subtotal.</summary>
public sealed record GroceryGroup(string Dish, IReadOnlyList<GroceryLine> Lines)
{
    public decimal Subtotal => Lines.Sum(l => l.Price);
}

/// <summary>The whole shopping list.</summary>
/// <param name="SkippedInFridge">Ingredients not bought because the fridge has enough.</param>
/// <param name="Unpriced">Spoonacular ingredients that aren't in our list, so can't be priced or stored.</param>
public sealed record GroceryList(IReadOnlyList<GroceryGroup> Groups, int SkippedInFridge, IReadOnlyList<string> Unpriced)
{
    public IEnumerable<GroceryLine> Lines => Groups.SelectMany(g => g.Lines);
    public decimal Total => Lines.Sum(l => l.Price);
}

/// <summary>A dish chosen for a list, with how many people it's for.</summary>
public sealed record PlannedDish(RecipeDetail Recipe, int People, string? MealType = null);

/// <summary>A dish card on the plan page: what it would cost to make, given the fridge.</summary>
public sealed record DishEstimate(RecipeDetail Recipe, int ToBuy, decimal Cost);
