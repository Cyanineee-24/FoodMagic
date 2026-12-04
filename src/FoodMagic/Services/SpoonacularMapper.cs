using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using FoodMagic.Models;

namespace FoodMagic.Services;

/// <summary>
/// Matches Spoonacular ingredients to our ingredient list, so their recipes can be checked against
/// the fridge. By Spoonacular id first, then by name ("bulb garlic" → Garlic, "spring onions" → Spring onion).
/// </summary>
public sealed class IngredientMatcher
{
    // Spoonacular names that mean one of ours but don't contain our name.
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["oil"] = "Cooking oil", ["vegetable oil"] = "Cooking oil", ["canola oil"] = "Cooking oil", ["olive oil"] = "Cooking oil",
        ["peanut oil"] = "Cooking oil", ["cooking oil"] = "Cooking oil", ["coconut oil"] = "Cooking oil",
        ["pepper"] = "Black pepper", ["black pepper"] = "Black pepper", ["salt and pepper"] = "Salt",
        ["onion"] = "Red onion", ["onions"] = "Red onion", ["yellow onion"] = "White onion",
        ["scallion"] = "Spring onion", ["green onion"] = "Spring onion",
        ["chicken"] = "Whole chicken", ["chicken thighs"] = "Chicken thigh", ["chicken breasts"] = "Chicken breast",
        ["rice"] = "Rice", ["white rice"] = "Rice", ["jasmine rice"] = "Rice", ["cooked rice"] = "Rice",
        ["flour"] = "All-purpose flour", ["all purpose flour"] = "All-purpose flour",
        ["granulated sugar"] = "Sugar", ["white sugar"] = "Sugar", ["fine sugar"] = "Sugar",
        ["egg"] = "Eggs", ["eggs"] = "Eggs", ["egg yolk"] = "Eggs", ["egg white"] = "Eggs",
        ["milk"] = "Fresh milk", ["whole milk"] = "Fresh milk",
        ["bok choy"] = "Pechay (bok choy)", ["string beans"] = "Sitaw (string beans)", ["green beans"] = "Baguio beans",
        ["bitter melon"] = "Ampalaya (bitter gourd)", ["chayote"] = "Sayote (chayote)", ["radish"] = "Labanos (radish)",
        ["daikon"] = "Labanos (radish)", ["taro"] = "Gabi (taro)", ["sweet potato"] = "Kamote (sweet potato)",
        ["shrimp paste"] = "Shrimp paste (bagoong alamang)", ["fish sauce"] = "Fish sauce (patis)",
        ["water spinach"] = "Kangkong", ["moringa"] = "Malunggay", ["calamansi juice"] = "Calamansi",
        ["bean sprouts"] = "Togue (mung bean sprouts)", ["mung beans"] = "Mung beans (monggo)",
        ["thai chili"] = "Siling labuyo (bird's eye chili)", ["bird's eye chili"] = "Siling labuyo (bird's eye chili)",
        ["chili pepper"] = "Siling labuyo (bird's eye chili)", ["red chili"] = "Siling labuyo (bird's eye chili)",
        ["cornstarch"] = "Cornstarch", ["corn starch"] = "Cornstarch", ["corn"] = "Sweet corn",
        ["water"] = "Water", ["ice"] = "Ice", ["peanuts"] = "Peanuts",

        // Synonyms for everyday Western ingredients. "A|B" means A, or B if A isn't in the list.
        // Pasta shapes all count as our pasta ("Spaghetti (pasta)", called "Spaghetti" before migration 014).
        ["pasta"] = "Spaghetti (pasta)|Spaghetti", ["spaghetti"] = "Spaghetti (pasta)|Spaghetti",
        ["penne"] = "Spaghetti (pasta)|Spaghetti", ["fusilli"] = "Spaghetti (pasta)|Spaghetti",
        ["rigatoni"] = "Spaghetti (pasta)|Spaghetti", ["linguine"] = "Spaghetti (pasta)|Spaghetti",
        ["fettuccine"] = "Spaghetti (pasta)|Spaghetti", ["angel hair pasta"] = "Spaghetti (pasta)|Spaghetti",
        ["macaroni"] = "Elbow macaroni|Spaghetti (pasta)|Spaghetti", ["elbow pasta"] = "Elbow macaroni|Spaghetti (pasta)|Spaghetti",
        // Sauces that are really tomato sauce (checked before "pasta" so "pasta sauce" isn't read as pasta).
        ["pasta sauce"] = "Tomato sauce", ["marinara sauce"] = "Tomato sauce", ["spaghetti sauce"] = "Tomato sauce",
        ["diced tomatoes"] = "Tomato sauce", ["crushed tomatoes"] = "Tomato sauce", ["canned tomatoes"] = "Tomato sauce",
        ["ketchup"] = "Tomato ketchup|Banana ketchup", ["catsup"] = "Tomato ketchup|Banana ketchup",
        ["mayo"] = "Mayonnaise",
        ["bread"] = "Loaf bread", ["white bread"] = "Loaf bread", ["sandwich bread"] = "Loaf bread",
        ["breadcrumbs"] = "Bread crumbs", ["panko"] = "Bread crumbs",
        ["sardines"] = "Canned sardines", ["tuna"] = "Canned tuna",
        ["hot dog"] = "Hotdog", ["hot dogs"] = "Hotdog", ["frankfurter"] = "Hotdog", ["frankfurters"] = "Hotdog",
        ["cream"] = "All-purpose cream", ["heavy cream"] = "All-purpose cream", ["whipping cream"] = "All-purpose cream",
        ["heavy whipping cream"] = "All-purpose cream", ["table cream"] = "All-purpose cream", ["all purpose cream"] = "All-purpose cream",
        ["cheddar"] = "Cheese", ["cheddar cheese"] = "Cheese", ["shredded cheese"] = "Cheese", ["grated cheese"] = "Cheese",
        ["parmesan"] = "Parmesan cheese|Cheese", ["mozzarella"] = "Mozzarella cheese|Cheese",
        ["yogurt"] = "Plain yogurt", ["greek yogurt"] = "Plain yogurt",
        ["oats"] = "Rolled oats", ["oatmeal"] = "Rolled oats", ["old fashioned oats"] = "Rolled oats",
        ["cinnamon"] = "Ground cinnamon", ["cumin"] = "Ground cumin", ["oregano"] = "Dried oregano", ["basil"] = "Dried basil",
        ["bicarbonate of soda"] = "Baking soda",
        ["lime"] = "Calamansi", ["lime juice"] = "Calamansi", ["lemon juice"] = "Lemon",
        ["chicken broth"] = "Chicken broth cube", ["chicken stock"] = "Chicken broth cube",
        ["beef broth"] = "Beef broth cube", ["beef stock"] = "Beef broth cube",
    };

    private readonly Dictionary<int, Ingredient> bySpoonacularId;
    private readonly Dictionary<string, Ingredient> byName;
    private readonly List<(string Name, Ingredient Ingredient)> wordMatches;

    public IngredientMatcher(IEnumerable<Ingredient> catalog)
    {
        var list = catalog.ToList();
        bySpoonacularId = list.Where(i => i.SpoonacularId is not null)
            .GroupBy(i => i.SpoonacularId!.Value).ToDictionary(g => g.Key, g => g.First());

        byName = new Dictionary<string, Ingredient>(StringComparer.OrdinalIgnoreCase);
        wordMatches = [];
        foreach (var i in list)
        {
            foreach (var name in NamesOf(i.Name))
            {
                byName.TryAdd(name, i);
                byName.TryAdd(SingularPhrase(name), i);
                wordMatches.Add((SingularPhrase(name), i));
            }
        }
        // Longest names first, so "sesame oil" wins over "oil" and "spring onion" over "onion".
        wordMatches.Sort((a, b) => b.Name.Length.CompareTo(a.Name.Length));
        // Aliases come after real names, so an ingredient that exists (e.g. "Olive oil") wins over its alias.
        // Only built-in ingredients are alias targets; a household's own ingredient matches by its name.
        foreach (var (alias, targets) in Aliases)
        {
            var target = targets.Split('|')
                .Select(name => list.FirstOrDefault(i => i.Name == name && i.HouseholdId is null))
                .FirstOrDefault(i => i is not null);
            if (target is not null) byName.TryAdd(alias, target);
        }
    }

    public Ingredient? Match(int? spoonacularId, string? name)
    {
        if (spoonacularId is { } id && bySpoonacularId.TryGetValue(id, out var byId)) return byId;

        var n = Clean(name);
        if (n.Length == 0) return null;
        if (byName.TryGetValue(n, out var exact)) return exact;
        var singular = SingularPhrase(n);
        if (byName.TryGetValue(singular, out var exactSingular)) return exactSingular;

        // One of our names appears as whole words inside theirs: "bulb garlic", "old ginger", "red wine vinegar".
        var padded = $" {singular} ";
        foreach (var (ours, ingredient) in wordMatches)
        {
            if (ours.Length >= 3 && padded.Contains($" {ours} ", StringComparison.Ordinal)) return ingredient;
        }
        return null;
    }

    /// <summary>"Pechay (bok choy)" → ["pechay (bok choy)", "pechay", "bok choy"].</summary>
    public static IEnumerable<string> NamesOf(string name)
    {
        var lower = name.ToLowerInvariant().Trim();
        yield return lower;
        var open = lower.IndexOf('(');
        var close = lower.IndexOf(')');
        if (open > 0 && close > open)
        {
            yield return lower[..open].Trim();
            yield return lower[(open + 1)..close].Trim();
        }
    }

    private static string Clean(string? name) =>
        Regex.Replace((name ?? "").ToLowerInvariant().Replace(',', ' '), @"\s+", " ").Trim();

    private static string SingularPhrase(string phrase) =>
        string.Join(' ', phrase.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(UnitService.Singular)).ToLowerInvariant();
}

/// <summary>Turns Spoonacular JSON into our RecipeDetail. Pure: takes the JSON and the ingredient matcher.</summary>
public static class SpoonacularMapper
{
    public static RecipeDetail ToDetail(JsonElement r, IngredientMatcher matcher)
    {
        var id = r.GetProperty("id").GetInt64();
        var lines = new List<RecipeLine>();
        if (r.TryGetProperty("extendedIngredients", out var ingredients) && ingredients.ValueKind == JsonValueKind.Array)
        {
            foreach (var x in ingredients.EnumerateArray())
            {
                var spId = x.TryGetProperty("id", out var idEl) && idEl.TryGetInt32(out var i) ? i : (int?)null;
                if (spId is < 0) continue; // non-food lines such as "kitchen twine"

                var name = Str(x, "nameClean") ?? Str(x, "name") ?? "";
                var original = Str(x, "original");
                var ingredient = matcher.Match(spId, name);
                decimal? quantity = null;
                if (ingredient is not null)
                {
                    // The recipe's own unit first: "5 cloves" garlic is listed in "metric" as just "5", which would read as 5 heads.
                    var unit = Str(x, "unit") ?? UnitInName(name);
                    quantity = (Num(x, "amount") is { } amt ? UnitService.ToBase(amt, unit, ingredient) : null)
                        ?? Convert(x, "metric", ingredient) ?? Convert(x, "us", ingredient);
                }
                lines.Add(new RecipeLine(ingredient, Capitalise(name), quantity, original));
            }
        }

        return new RecipeDetail
        {
            Key = new RecipeKey(RecipeSource.Spoonacular, id),
            Name = Str(r, "title") ?? "Recipe",
            Tagline = Str(r, "sourceName") is { Length: > 0 } source ? $"From {source}" : null,
            MealTypes = MealTypesOf(r),
            Servings = r.TryGetProperty("servings", out var s) && s.TryGetInt32(out var sv) && sv > 0 ? sv : 1,
            PrepMinutes = PositiveInt(r, "preparationMinutes"),
            CookMinutes = PositiveInt(r, "cookingMinutes"),
            ReadyInMinutes = PositiveInt(r, "readyInMinutes"),
            Method = Steps(r),
            PhotoUrl = Str(r, "image"),
            Lines = lines,
            SourceName = Str(r, "sourceName") ?? Str(r, "creditsText"),
            SourceUrl = Str(r, "sourceUrl") ?? Str(r, "spoonacularSourceUrl"),
        };
    }

    /// <summary>Our meal types from Spoonacular's dishTypes ("main course" counts as lunch and dinner).</summary>
    public static IReadOnlyList<string> MealTypesOf(JsonElement r)
    {
        var types = new SortedSet<string>();
        if (!r.TryGetProperty("dishTypes", out var dish) || dish.ValueKind != JsonValueKind.Array) return [];
        foreach (var d in dish.EnumerateArray().Select(x => x.GetString()?.ToLowerInvariant() ?? ""))
        {
            switch (d)
            {
                case "breakfast" or "morning meal" or "brunch": types.Add("breakfast"); break;
                case "lunch": types.Add("lunch"); break;
                case "dinner": types.Add("dinner"); break;
                case "main course" or "main dish": types.Add("lunch"); types.Add("dinner"); break;
                case "snack" or "appetizer" or "fingerfood" or "antipasti" or "starter": types.Add("snack"); break;
                case "dessert": types.Add("dessert"); break;
                case "beverage" or "drink": types.Add("drink"); break;
            }
        }
        return types.ToList();
    }

    /// <summary>Spoonacular's dish type to ask for, for one of our meal types.</summary>
    public static string TypeFor(string mealType) => mealType switch
    {
        "breakfast" => "breakfast",
        "snack" => "snack",
        "dessert" => "dessert",
        "drink" => "drink",
        _ => "main course",
    };

    private static readonly HashSet<string> UnitWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "clove", "head", "bulb", "bunch", "sprig", "stalk", "slice", "leaf",
    };

    /// <summary>Spoonacular sometimes puts the unit in the name with an empty unit: "5" + "garlic cloves".</summary>
    public static string? UnitInName(string name)
    {
        var last = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        return last is not null && UnitWords.Contains(UnitService.Singular(last)) ? last : null;
    }

    private static decimal? Convert(JsonElement x, string system, Ingredient ingredient)
    {
        if (!x.TryGetProperty("measures", out var m) || !m.TryGetProperty(system, out var sys)) return null;
        var amount = Num(sys, "amount");
        return amount is null ? null : UnitService.ToBase(amount.Value, Str(sys, "unitShort"), ingredient);
    }

    private static IReadOnlyList<string> Steps(JsonElement r)
    {
        if (r.TryGetProperty("analyzedInstructions", out var ai) && ai.ValueKind == JsonValueKind.Array)
        {
            var steps = ai.EnumerateArray()
                .Where(block => block.TryGetProperty("steps", out var st) && st.ValueKind == JsonValueKind.Array)
                .SelectMany(block => block.GetProperty("steps").EnumerateArray())
                .Select(st => Str(st, "step")?.Trim())
                .Where(st => !string.IsNullOrEmpty(st))
                .Select(st => st!)
                .ToList();
            if (steps.Count > 0) return steps;
        }

        // Fall back to the plain instructions text (sometimes HTML).
        var text = Str(r, "instructions");
        if (string.IsNullOrWhiteSpace(text)) return [];
        var plain = WebUtility.HtmlDecode(Regex.Replace(text, "<[^>]+>", "\n"));
        return plain.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;

    private static decimal? Num(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d) ? d : null;

    private static int? PositiveInt(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) && i > 0 ? i : null;

    private static string Capitalise(string s) =>
        s.Length == 0 ? s : char.ToUpper(s[0], CultureInfo.InvariantCulture) + s[1..];
}
