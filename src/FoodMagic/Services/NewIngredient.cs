using System.Text.RegularExpressions;
using FoodMagic.Models;

namespace FoodMagic.Services;

/// <summary>What someone typed in the "Add a new ingredient" form.</summary>
public sealed class NewIngredientForm
{
    public string Name { get; set; } = "";
    public string Category { get; set; } = "Pantry";
    /// <summary>"g", "ml" or "pc".</summary>
    public string BaseUnit { get; set; } = "g";
    /// <summary>Optional price in pesos; empty means no price.</summary>
    public string PriceText { get; set; } = "";
    /// <summary>What the price is per, in base units (1000 = per kg / L, 1 = per piece).</summary>
    public decimal PerQuantity { get; set; } = 1000;
}

/// <summary>A checked new ingredient, ready to save.</summary>
public sealed record NewIngredient(string Name, string Category, string BaseUnit, decimal? Price, decimal? PerQuantity);

/// <summary>Rules for household-made ingredients, kept here so they can be unit tested.</summary>
public static partial class NewIngredientRules
{
    public const int MaxName = 60;
    public static readonly string[] BaseUnits = ["g", "ml", "pc"];

    /// <summary>"  pasta   sauce " → "Pasta sauce": single spaces, first letter capital (like the built-in names).</summary>
    public static string CleanName(string? name)
    {
        var n = Spaces().Replace(name ?? "", " ").Trim();
        return n.Length == 0 ? n : char.ToUpperInvariant(n[0]) + n[1..];
    }

    /// <summary>The built-in or household ingredient that already has this name (any capitals), if one does.</summary>
    public static Ingredient? Existing(string name, IEnumerable<Ingredient> catalog)
    {
        var n = CleanName(name);
        return catalog.FirstOrDefault(i => string.Equals(i.Name, n, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>"What the price is per" choices for a base unit: per kg, 500 g, 250 g · per L, 500 ml · per piece.</summary>
    public static IReadOnlyList<PriceUnit> PriceUnitsFor(string baseUnit) =>
        PriceUnits.For(new Ingredient { BaseUnit = baseUnit, Units = [] }, null);

    /// <summary>Checks the form. Returns the ingredient to save, or the errors by field (name, category, unit, price).</summary>
    public static (NewIngredient? Value, Dictionary<string, string> Errors) Validate(NewIngredientForm form)
    {
        var errors = new Dictionary<string, string>();
        var name = CleanName(form.Name);
        if (name.Length < 2) errors["name"] = "Name it, e.g. Pasta sauce.";
        else if (name.Length > MaxName) errors["name"] = $"Keep the name under {MaxName} characters.";

        if (!FridgeView.Categories.Contains(form.Category)) errors["category"] = "Choose a category.";
        if (!BaseUnits.Contains(form.BaseUnit)) errors["unit"] = "Choose grams, millilitres or pieces.";

        decimal? price = null;
        if (!string.IsNullOrWhiteSpace(form.PriceText))
        {
            var p = UnitService.ParseAmount(form.PriceText.Replace("₱", ""));
            if (p is null or > 1_000_000) errors["price"] = "Enter a price in pesos, like 85, or leave it empty.";
            else price = decimal.Round(p.Value, 2);
        }

        var per = PriceUnitsFor(form.BaseUnit).Any(u => u.PerQuantity == form.PerQuantity)
            ? form.PerQuantity
            : PriceUnitsFor(form.BaseUnit)[0].PerQuantity;

        return errors.Count > 0
            ? (null, errors)
            : (new NewIngredient(name, form.Category, form.BaseUnit, price, price is null ? null : per), errors);
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
