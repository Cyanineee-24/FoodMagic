using FoodMagic.Models;

namespace FoodMagic.Services;

/// <summary>Display text for recipes: facts, meal type names, placeholder colours. Pure, so it is unit tested.</summary>
public static class RecipeLook
{
    // Warm food-photo browns and greens from the mockups, used when a recipe has no photo.
    private static readonly string[] Colours = ["#8A5A2E", "#6E5A7E", "#A0703A", "#6F8A4E", "#B88A3A", "#7A4A2A", "#5E7A4A"];

    public static string ColourFor(string name)
    {
        var hash = 0;
        foreach (var c in name) hash = unchecked(hash * 31 + c);
        return Colours[(int)((uint)hash % Colours.Length)];
    }

    /// <summary>"Breakfast", "Lunch"… for one of our meal types.</summary>
    public static string MealLabel(string mealType) =>
        mealType.Length == 0 ? mealType : char.ToUpperInvariant(mealType[0]) + mealType[1..];

    /// <summary>
    /// The four facts on a card: Prep, Cook, Serves, Difficulty (or Ready in / ingredient count for Spoonacular).
    /// Pass people when the card's amounts are scaled, so "Serves" matches.
    /// </summary>
    public static IReadOnlyList<string> Facts(RecipeDetail r, int? people = null)
    {
        var facts = new List<string>();
        if (r.PrepMinutes is { } prep) facts.Add($"Prep {prep} min");
        if (r.CookMinutes is { } cook) facts.Add($"Cook {cook} min");
        if (r.PrepMinutes is null && r.CookMinutes is null && r.ReadyInMinutes is { } ready) facts.Add($"Ready in {ready} min");
        facts.Add($"Serves {people ?? r.Servings}");
        if (!string.IsNullOrEmpty(r.Difficulty)) facts.Add(r.Difficulty);
        else facts.Add($"{r.Lines.Count} ingredients");
        return facts;
    }

    /// <summary>"Our recipes · Filipino classic", "Your household's recipe", "Spoonacular · From Test Kitchen".</summary>
    public static string Kicker(RecipeDetail r) => r switch
    {
        { Source: RecipeSource.Spoonacular } => r.SourceName is { Length: > 0 } s ? $"Spoonacular · {s}" : "Spoonacular",
        { IsHouseholdRecipe: true } => "Your household's recipe",
        _ => "Our recipes · Filipino classic",
    };

    /// <summary>"Scaled from 6 servings to 4." or null when no scaling happens.</summary>
    public static string? ScaleNote(RecipeDetail r, int people) =>
        r.Servings == people ? null : $"Scaled from {r.Servings} {(r.Servings == 1 ? "serving" : "servings")} to {people}.";
}
