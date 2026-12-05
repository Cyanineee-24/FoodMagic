using FoodMagic.Models;

namespace FoodMagic.Services;

/// <summary>How one recipe line compares with the fridge, for a given number of people.</summary>
/// <param name="Needed">Amount needed in the base unit, scaled; null when the recipe's amount couldn't be converted.</param>
/// <param name="Have">Amount in the fridge (0 when it isn't there).</param>
public sealed record LineCheck(RecipeLine Line, decimal? Needed, decimal Have, bool IsStaple, bool Enough)
{
    public Ingredient? Ingredient => Line.Ingredient;
    public string Name => Ingredient?.Name ?? Line.Name;
}

/// <summary>A recipe checked against the fridge.</summary>
public sealed record RecipeCheck(RecipeDetail Recipe, int People, IReadOnlyList<LineCheck> Lines)
{
    /// <summary>Lines that are checked against the fridge (everything except staples).</summary>
    public IEnumerable<LineCheck> Checked => Lines.Where(l => !l.IsStaple);
    public IReadOnlyList<LineCheck> Staples => Lines.Where(l => l.IsStaple).ToList();
    public IReadOnlyList<LineCheck> Missing => Checked.Where(l => !l.Enough).ToList();
    public int MissingCount => Missing.Count;
    public bool CanCookNow => MissingCount == 0;

    /// <summary>How many non-staple ingredients the fridge covers; used to rank recipes that use more of it first.</summary>
    public int UsedFromFridge => Checked.Count(l => l.Enough);
}

/// <summary>One row of the "Cooked it?" dialog: what comes out of the fridge.</summary>
public sealed record Deduction(Ingredient Ingredient, decimal Used, decimal Left);

/// <summary>A row the dialog can't take out of the fridge, and why.</summary>
public sealed record NotDeducted(string Name, string Reason);

/// <summary>
/// Scaling, the missing-ingredient check and the cooking deduction. Pure functions, no database,
/// so they are unit tested directly.
/// </summary>
public static class RecipeMath
{
    /// <summary>Amounts are compared to 2 decimals so 499.999 g counts as 500 g.</summary>
    private static decimal R(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    /// <summary>A recipe for 4 cooked for 6 uses 1.5 × every amount.</summary>
    public static decimal Factor(int recipeServings, int people) =>
        recipeServings <= 0 || people <= 0 ? 1 : (decimal)people / recipeServings;

    public static decimal? Scale(decimal? quantity, int recipeServings, int people) =>
        quantity is null ? null : R(quantity.Value * Factor(recipeServings, people));

    /// <summary>
    /// Merges lines for the same ingredient (Spoonacular sometimes lists chicken twice): known amounts are added up.
    /// Lines that didn't match an ingredient stay separate.
    /// </summary>
    public static IReadOnlyList<RecipeLine> MergeLines(IEnumerable<RecipeLine> lines)
    {
        var result = new List<RecipeLine>();
        foreach (var group in lines.GroupBy(l => l.Ingredient?.Id))
        {
            if (group.Key is null)
            {
                result.AddRange(group);
                continue;
            }

            var known = group.Where(l => l.Quantity is not null).ToList();
            var first = group.First();
            result.Add(first with { Quantity = known.Count == 0 ? null : known.Sum(l => l.Quantity!.Value) });
        }
        return result;
    }

    /// <summary>
    /// Checks every line against the fridge. Staples (by the household's setting, else the ingredient's)
    /// are assumed at home. A line is enough when the fridge has at least the scaled amount, or, when the
    /// amount is unknown, when the fridge has some of it. Unmatched ingredients are always missing.
    /// </summary>
    public static RecipeCheck Check(RecipeDetail recipe, int people, IReadOnlyDictionary<long, FridgeRow> fridge)
    {
        var checks = new List<LineCheck>();
        foreach (var line in MergeLines(recipe.Lines))
        {
            var needed = Scale(line.Quantity, recipe.Servings, people);
            // You can't buy or use 3.75 bay leaves: things counted in pieces round up to whole pieces.
            if (needed is { } n && line.Ingredient?.BaseUnit == "pc") needed = Math.Ceiling(n);
            if (line.Ingredient is null)
            {
                checks.Add(new LineCheck(line, needed, 0, IsStaple: false, Enough: false));
                continue;
            }

            fridge.TryGetValue(line.Ingredient.Id, out var row);
            var have = row?.Quantity ?? 0;
            var staple = row?.IsStaple ?? line.Ingredient.IsStaple;
            var enough = staple || (needed is null ? have > 0 : R(have) >= R(needed.Value));
            checks.Add(new LineCheck(line, needed, have, staple, enough));
        }

        return new RecipeCheck(recipe, people, checks);
    }

    /// <summary>
    /// What cooking takes out of the fridge: the scaled amount of every non-staple ingredient, never
    /// more than what's there. Lines with unknown amounts, or not in the fridge, are listed separately.
    /// </summary>
    public static (IReadOnlyList<Deduction> Deductions, IReadOnlyList<NotDeducted> Skipped) Deductions(RecipeCheck check)
    {
        var deductions = new List<Deduction>();
        var skipped = new List<NotDeducted>();
        foreach (var line in check.Checked)
        {
            if (line.Ingredient is null)
            {
                skipped.Add(new NotDeducted(line.Name, "not in our ingredient list"));
            }
            else if (line.Have <= 0)
            {
                skipped.Add(new NotDeducted(line.Name, "not in the fridge"));
            }
            else if (line.Needed is null)
            {
                skipped.Add(new NotDeducted(line.Name, "amount not known"));
            }
            else
            {
                var used = Math.Min(line.Needed.Value, line.Have);
                deductions.Add(new Deduction(line.Ingredient, R(used), R(Math.Max(0, line.Have - line.Needed.Value))));
            }
        }
        return (deductions, skipped);
    }

    /// <summary>
    /// The "what was used" lines in the Cooked dialog ("Chicken", "−500 g"), in recipe order, at most <paramref name="max"/>; the rest is summed up as "and 3 more".
    /// </summary>
    public static (IReadOnlyList<(string Name, string Amount)> Lines, string? More) UsedSummary(IReadOnlyList<Deduction> deductions, int max = 6)
    {
        var used = deductions.Where(d => d.Used > 0).ToList();
        var shown = used.Count > max ? max - 1 : used.Count;
        var lines = used.Take(shown).Select(d => (d.Ingredient.Name, "−" + UnitService.Format(d.Used, d.Ingredient))).ToList();
        var rest = used.Count - shown;
        return (lines, rest > 0 ? $"and {rest} more" : null);
    }

    /// <summary>"Missing radish, kangkong" for cards.</summary>
    public static string MissingText(RecipeCheck check) =>
        "Missing " + string.Join(", ", check.Missing.Select(m => ShortName(m.Name).ToLowerInvariant()));

    /// <summary>"Labanos (radish)" → "Labanos"; plain names unchanged.</summary>
    public static string ShortName(string name)
    {
        var paren = name.IndexOf(" (", StringComparison.Ordinal);
        return paren > 0 ? name[..paren] : name;
    }
}
