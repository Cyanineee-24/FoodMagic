namespace FoodMagic.Models;

/// <summary>One line of the household fridge, joined with its ingredient and who last changed it.</summary>
/// <param name="StapleOverride">The fridge's own staple setting; null means "use the ingredient's default".</param>
public sealed record FridgeRow(
    Ingredient Ingredient,
    decimal Quantity,
    bool? StapleOverride,
    DateTimeOffset UpdatedAt,
    string? UpdatedByName)
{
    public long IngredientId => Ingredient.Id;
    public string Name => Ingredient.Name;
    public string Category => Ingredient.Category;

    /// <summary>Staples are assumed at home: left off shopping lists and not deducted when cooking.</summary>
    public bool IsStaple => StapleOverride ?? Ingredient.IsStaple;
}

/// <summary>A category chip on the Fridge page: "Produce 9".</summary>
public sealed record CategoryCount(string Category, int Count);

/// <summary>A unit someone can type an amount in: its name and how many base units (g, ml or pc) one of it is.</summary>
public sealed record UnitOption(string Name, decimal Factor);
