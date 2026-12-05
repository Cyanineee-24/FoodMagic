using System.Text.Json;
using FoodMagic.Models;
using FoodMagic.Services;

namespace FoodMagic.Tests;

/// <summary>A small ingredient list shaped like the seed (ids, units, display units, staples, Spoonacular ids).</summary>
internal static class Catalog
{
    public static readonly Ingredient Chicken = new() { Id = 1, Name = "Chicken, cut up", Category = "Meat and fish", BaseUnit = "g" };
    public static readonly Ingredient WholeChicken = new() { Id = 2, Name = "Whole chicken", Category = "Meat and fish", BaseUnit = "g", SpoonacularId = 5006 };
    public static readonly Ingredient Garlic = new() { Id = 3, Name = "Garlic", Category = "Produce", BaseUnit = "g", DisplayUnit = "head", GramsPerDisplayUnit = 40, SpoonacularId = 11215 };
    public static readonly Ingredient Ginger = new() { Id = 4, Name = "Ginger", Category = "Produce", BaseUnit = "g", SpoonacularId = 11216 };
    public static readonly Ingredient SoySauce = new() { Id = 5, Name = "Soy sauce", Category = "Pantry", BaseUnit = "ml", IsStaple = true, SpoonacularId = 16124 };
    public static readonly Ingredient Vinegar = new() { Id = 6, Name = "Vinegar", Category = "Pantry", BaseUnit = "ml", IsStaple = true, SpoonacularId = 2053 };
    public static readonly Ingredient BayLeaves = new() { Id = 7, Name = "Bay leaves", Category = "Pantry", BaseUnit = "pc", SpoonacularId = 2004 };
    public static readonly Ingredient Eggs = new() { Id = 8, Name = "Eggs", Category = "Dairy and eggs", BaseUnit = "pc", SpoonacularId = 1123 };
    public static readonly Ingredient SpringOnion = new() { Id = 9, Name = "Spring onion", Category = "Produce", BaseUnit = "g", DisplayUnit = "bundle", GramsPerDisplayUnit = 50, SpoonacularId = 11291 };
    public static readonly Ingredient Radish = new() { Id = 10, Name = "Labanos (radish)", Category = "Produce", BaseUnit = "g" };
    public static readonly Ingredient Kangkong = new() { Id = 11, Name = "Kangkong", Category = "Produce", BaseUnit = "g" };
    public static readonly Ingredient Ampalaya = new() { Id = 12, Name = "Ampalaya (bitter gourd)", Category = "Produce", BaseUnit = "g" };
    public static readonly Ingredient Oil = new() { Id = 13, Name = "Cooking oil", Category = "Pantry", BaseUnit = "ml", IsStaple = true, SpoonacularId = 4513 };
    public static readonly Ingredient SesameOil = new() { Id = 14, Name = "Sesame oil", Category = "Pantry", BaseUnit = "ml" };
    public static readonly Ingredient Salt = new() { Id = 15, Name = "Salt", Category = "Pantry", BaseUnit = "g", IsStaple = true, SpoonacularId = 2047 };
    public static readonly Ingredient Pork = new() { Id = 16, Name = "Pork belly", Category = "Meat and fish", BaseUnit = "g" };

    public static readonly Ingredient[] All = [Chicken, WholeChicken, Garlic, Ginger, SoySauce, Vinegar, BayLeaves, Eggs, SpringOnion, Radish, Kangkong, Ampalaya, Oil, SesameOil, Salt, Pork];

    public static Dictionary<long, FridgeRow> Fridge(params (Ingredient Ingredient, decimal Quantity)[] items) =>
        items.ToDictionary(i => i.Ingredient.Id, i => new FridgeRow(i.Ingredient, i.Quantity, null, DateTimeOffset.UtcNow, null));

    public static RecipeDetail Recipe(string name, int servings, params (Ingredient Ingredient, decimal? Quantity)[] lines) => new()
    {
        Key = new RecipeKey(RecipeSource.Own, Math.Abs(name.GetHashCode()) + 1),
        Name = name,
        Servings = servings,
        MealTypes = ["lunch", "dinner"],
        Lines = lines.Select(l => new RecipeLine(l.Ingredient, l.Ingredient.Name, l.Quantity)).ToList(),
    };
}

public class UnitConversionTests
{
    [Theory]
    [InlineData(2, "Tbsps", 30)]
    [InlineData(1, "cup", 240)]
    [InlineData(1, "tsp", 5)]
    [InlineData(232, "ml", 232)]
    [InlineData(0.5, "l", 500)]
    public void Volumes_become_millilitres(decimal amount, string unit, decimal expected) =>
        Assert.Equal(expected, UnitService.ToBase(amount, unit, Catalog.SoySauce));

    [Theory]
    [InlineData(3, "lb", 1360.8)]
    [InlineData(653.173, "g", 653.173)]
    [InlineData(1.5, "kg", 1500)]
    [InlineData(8, "oz", 226.8)]
    public void Weights_become_grams(decimal amount, string unit, decimal expected) =>
        Assert.Equal(expected, UnitService.ToBase(amount, unit, Catalog.Chicken));

    [Theory]
    [InlineData(1, "bulb", 40)]    // a bulb of garlic is a head
    [InlineData(2, "heads", 80)]
    [InlineData(4, "cloves", 20)]
    [InlineData(1, "", 40)]        // "1 garlic" = one head
    [InlineData(1, "tbsp", 15)]    // a tablespoon of minced garlic, at 1 g per ml
    public void Garlic_understands_heads_bulbs_and_cloves(decimal amount, string unit, decimal expected) =>
        Assert.Equal(expected, UnitService.ToBase(amount, unit, Catalog.Garlic));

    [Fact]
    public void Bunches_use_the_bundle_size() =>
        Assert.Equal(150, UnitService.ToBase(3, "bunches", Catalog.SpringOnion));

    [Theory]
    [InlineData(2, "", 2)]
    [InlineData(3, "large", 3)]
    [InlineData(1, "pc", 1)]
    public void Pieces_are_counted(decimal amount, string unit, decimal expected) =>
        Assert.Equal(expected, UnitService.ToBase(amount, unit, Catalog.Eggs));

    [Fact]
    public void Unknowable_amounts_are_null()
    {
        Assert.Null(UnitService.ToBase(3, "slices", Catalog.Ginger));
        Assert.Null(UnitService.ToBase(4, "servings", Catalog.Salt));
        Assert.Null(UnitService.ToBase(100, "g", Catalog.Eggs));   // grams of eggs can't become pieces
        Assert.Null(UnitService.ToBase(-1, "g", Catalog.Ginger));
    }

    [Fact]
    public void Units_offered_for_an_ingredient()
    {
        Assert.Equal(["g", "kg", "head"], UnitService.UnitsFor(Catalog.Garlic));
        Assert.Equal(["ml", "L", "tsp", "tbsp", "cup"], UnitService.UnitsFor(Catalog.SoySauce));
        Assert.Equal(["pc"], UnitService.UnitsFor(Catalog.Eggs));
    }
}

public class RecipeMathTests
{
    private static readonly RecipeDetail Adobo = Catalog.Recipe("Chicken adobo", 4,
        (Catalog.Chicken, 1000), (Catalog.Garlic, 30), (Catalog.SoySauce, 120), (Catalog.Vinegar, 120), (Catalog.BayLeaves, 3));

    [Theory]
    [InlineData(4, 6, 1.5)]
    [InlineData(4, 2, 0.5)]
    [InlineData(6, 4, 0.6667)]
    [InlineData(0, 4, 1)]
    public void Scaling_factor_is_people_over_servings(int servings, int people, decimal expected) =>
        Assert.Equal(expected, decimal.Round(RecipeMath.Factor(servings, people), 4));

    [Theory]
    [InlineData("leaves", "leaf")]
    [InlineData("loaves", "loaf")]
    [InlineData("cloves", "clove")]
    [InlineData("olives", "olive")]
    [InlineData("bunches", "bunch")]
    [InlineData("tomatoes", "tomato")]
    [InlineData("berries", "berry")]
    [InlineData("glass", "glass")]
    public void Singular_words(string plural, string singular) => Assert.Equal(singular, UnitService.Singular(plural));

    [Fact]
    public void Amounts_scale_and_round_to_two_decimals()
    {
        Assert.Equal(1500m, RecipeMath.Scale(1000, 4, 6));
        Assert.Equal(666.67m, RecipeMath.Scale(1000, 6, 4));
        Assert.Null(RecipeMath.Scale(null, 4, 6));
    }

    [Fact]
    public void Everything_in_the_fridge_means_cook_now_and_staples_are_not_checked()
    {
        var fridge = Catalog.Fridge((Catalog.Chicken, 1200), (Catalog.Garlic, 120), (Catalog.BayLeaves, 12));

        var check = RecipeMath.Check(Adobo, 4, fridge);

        Assert.True(check.CanCookNow);
        Assert.Equal(["Soy sauce", "Vinegar"], check.Staples.Select(s => s.Name));
        Assert.Equal(3, check.UsedFromFridge);
    }

    [Fact]
    public void Too_little_counts_as_missing_once_scaled_up()
    {
        var fridge = Catalog.Fridge((Catalog.Chicken, 1200), (Catalog.Garlic, 120), (Catalog.BayLeaves, 12));

        var forSix = RecipeMath.Check(Adobo, 6, fridge);   // needs 1,500 g chicken

        Assert.Equal(["Chicken, cut up"], forSix.Missing.Select(m => m.Name));
        Assert.Equal(1500, forSix.Missing[0].Needed);
    }

    [Fact]
    public void Pieces_round_up_to_whole_pieces()
    {
        var fridge = Catalog.Fridge((Catalog.Chicken, 2000), (Catalog.Garlic, 120), (Catalog.BayLeaves, 4));

        var forFive = RecipeMath.Check(Adobo, 5, fridge);   // 3 bay leaves × 1.25 = 3.75 → 4

        Assert.Equal(4, forFive.Lines.Single(l => l.Name == "Bay leaves").Needed);
        Assert.Equal(37.5m, forFive.Lines.Single(l => l.Name == "Garlic").Needed);   // grams stay exact
        Assert.True(forFive.CanCookNow);
    }

    [Fact]
    public void A_household_can_make_something_a_staple()
    {
        var fridge = Catalog.Fridge((Catalog.Chicken, 1200), (Catalog.Garlic, 120));
        fridge[Catalog.BayLeaves.Id] = new FridgeRow(Catalog.BayLeaves, 0, StapleOverride: true, DateTimeOffset.UtcNow, null);

        Assert.True(RecipeMath.Check(Adobo, 4, fridge).CanCookNow);
    }

    [Fact]
    public void Unknown_amounts_only_need_some_in_the_fridge_and_unmatched_lines_are_missing()
    {
        var recipe = Catalog.Recipe("Ginger tea", 2, (Catalog.Ginger, null)) with
        {
            Lines = [new RecipeLine(Catalog.Ginger, "Ginger", null), new RecipeLine(null, "Basil", null)],
        };

        var check = RecipeMath.Check(recipe, 2, Catalog.Fridge((Catalog.Ginger, 5)));

        Assert.Equal(["Basil"], check.Missing.Select(m => m.Name));
    }

    [Fact]
    public void Lines_for_the_same_ingredient_are_merged()
    {
        var lines = RecipeMath.MergeLines([
            new RecipeLine(Catalog.WholeChicken, "chicken", 653),
            new RecipeLine(Catalog.WholeChicken, "chicken", null),
            new RecipeLine(Catalog.Garlic, "garlic", 40),
            new RecipeLine(null, "basil", null),
        ]);

        Assert.Equal(3, lines.Count);
        Assert.Equal(653, lines.Single(l => l.Ingredient == Catalog.WholeChicken).Quantity);
    }

    [Fact]
    public void Cooking_deducts_the_scaled_amount_but_never_more_than_is_there()
    {
        var fridge = Catalog.Fridge((Catalog.Chicken, 1200), (Catalog.Garlic, 20), (Catalog.BayLeaves, 12));
        var check = RecipeMath.Check(Adobo, 4, fridge);

        var (deductions, skipped) = RecipeMath.Deductions(check);

        var byName = deductions.ToDictionary(d => d.Ingredient.Name);
        Assert.Equal((1000m, 200m), (byName["Chicken, cut up"].Used, byName["Chicken, cut up"].Left));
        Assert.Equal((20m, 0m), (byName["Garlic"].Used, byName["Garlic"].Left));      // only 20 g there
        Assert.Equal((3m, 9m), (byName["Bay leaves"].Used, byName["Bay leaves"].Left));
        Assert.DoesNotContain(deductions, d => d.Ingredient.IsStaple);                 // staples never deducted
        Assert.Empty(skipped);
    }

    [Fact]
    public void Missing_and_unknown_lines_are_listed_as_not_deducted()
    {
        var recipe = Adobo with { Lines = [.. Adobo.Lines, new RecipeLine(Catalog.Ginger, "Ginger", null), new RecipeLine(null, "Basil", 10)] };
        var check = RecipeMath.Check(recipe, 4, Catalog.Fridge((Catalog.Chicken, 1200), (Catalog.Ginger, 50)));

        var (_, skipped) = RecipeMath.Deductions(check);

        Assert.Contains(new NotDeducted("Garlic", "not in the fridge"), skipped);
        Assert.Contains(new NotDeducted("Ginger", "amount not known"), skipped);
        Assert.Contains(new NotDeducted("Basil", "not in our ingredient list"), skipped);
    }

    [Fact]
    public void Missing_text_uses_short_lowercase_names()
    {
        var sinigang = Catalog.Recipe("Sinigang", 4, (Catalog.Pork, 800), (Catalog.Radish, 200), (Catalog.Kangkong, 250));
        var check = RecipeMath.Check(sinigang, 4, Catalog.Fridge((Catalog.Pork, 1000)));

        Assert.Equal("Missing labanos, kangkong", RecipeMath.MissingText(check));
    }

    [Theory]
    [InlineData("own-12", RecipeSource.Own, 12)]
    [InlineData("SP-715538", RecipeSource.Spoonacular, 715538)]
    public void Recipe_keys_round_trip(string text, RecipeSource source, long id)
    {
        var key = RecipeKey.Parse(text);
        Assert.Equal(new RecipeKey(source, id), key);
        Assert.Equal(text.ToLowerInvariant(), key.ToString());
    }

    [Theory]
    [InlineData("own-")]
    [InlineData("xx-1")]
    [InlineData("own--3")]
    [InlineData("12")]
    [InlineData(null)]
    public void Bad_recipe_keys_are_rejected(string? text) => Assert.Null(RecipeKey.Parse(text));
}

public class SpoonacularMappingTests
{
    private static readonly IngredientMatcher Matcher = new(Catalog.All);

    [Theory]
    [InlineData(11215, "bulb garlic", "Garlic")]          // by Spoonacular id
    [InlineData(null, "old ginger", "Ginger")]           // our name inside theirs
    [InlineData(null, "spring onions", "Spring onion")]  // plural
    [InlineData(null, "red wine vinegar", "Vinegar")]
    [InlineData(null, "sesame oil", "Sesame oil")]       // longest match wins over "oil"
    [InlineData(null, "olive oil", "Cooking oil")]       // alias
    [InlineData(null, "bok choy", null)]                 // alias to an ingredient not in this small list
    [InlineData(null, "bitter melon", "Ampalaya (bitter gourd)")]
    [InlineData(null, "radish", "Labanos (radish)")]     // the English name in brackets
    [InlineData(null, "chicken", "Whole chicken")]
    [InlineData(null, "basil", null)]
    public void Spoonacular_ingredients_match_ours(int? id, string name, string? expected) =>
        Assert.Equal(expected, Matcher.Match(id, name)?.Name);

    // A made-up recipe in Spoonacular's JSON shape (not real Spoonacular content).
    private const string Json = """
    {
      "id": 990001, "title": "Test garlic chicken", "servings": 4, "readyInMinutes": 40,
      "preparationMinutes": -1, "cookingMinutes": null, "sourceName": "Test Kitchen", "sourceUrl": "https://example.com/r",
      "image": "https://img.example/990001.jpg", "dishTypes": ["main course", "dinner"],
      "extendedIngredients": [
        { "id": 5006, "name": "chicken", "amount": 3, "unit": "lb", "original": "1 3-lb whole chicken",
          "measures": { "us": { "amount": 3, "unitShort": "lb" }, "metric": { "amount": 1360.8, "unitShort": "g" } } },
        { "id": 11215, "name": "bulb garlic", "amount": 1, "unit": "", "original": "1 bulb garlic",
          "measures": { "us": { "amount": 1, "unitShort": "" }, "metric": { "amount": 1, "unitShort": "" } } },
        { "id": 16124, "name": "soy sauce", "amount": 2, "unit": "Tbsps", "original": "2 tbsp soy sauce",
          "measures": { "us": { "amount": 2, "unitShort": "Tbsps" }, "metric": { "amount": 2, "unitShort": "Tbsps" } } },
        { "id": 11216, "name": "old ginger", "amount": 3, "unit": "slices", "original": "3 slices ginger",
          "measures": { "us": { "amount": 3, "unitShort": "slice" }, "metric": { "amount": 3, "unitShort": "slice" } } },
        { "id": 10211215, "name": "garlic cloves", "amount": 5, "unit": "", "original": "5 garlic cloves",
          "measures": { "us": { "amount": 5, "unitShort": "" }, "metric": { "amount": 5, "unitShort": "" } } },
        { "id": 2044, "name": "basil", "amount": 2, "unit": "leaves", "original": "2 basil leaves",
          "measures": { "us": { "amount": 2, "unitShort": "leaf" }, "metric": { "amount": 2, "unitShort": "leaf" } } },
        { "id": -1, "name": "kitchen twine", "amount": 1, "unit": "serving", "original": "kitchen twine",
          "measures": { "us": { "amount": 1, "unitShort": "serving" }, "metric": { "amount": 1, "unitShort": "serving" } } }
      ],
      "analyzedInstructions": [ { "name": "", "steps": [ { "number": 1, "step": "Rub the chicken." }, { "number": 2, "step": "Roast it." } ] } ]
    }
    """;

    [Fact]
    public void A_spoonacular_recipe_becomes_our_shape()
    {
        using var doc = JsonDocument.Parse(Json);
        var r = SpoonacularMapper.ToDetail(doc.RootElement, Matcher);

        Assert.Equal(new RecipeKey(RecipeSource.Spoonacular, 990001), r.Key);
        Assert.Equal("Test garlic chicken", r.Name);
        Assert.Equal(4, r.Servings);
        Assert.Null(r.PrepMinutes);                     // -1 means unknown
        Assert.Equal(40, r.ReadyInMinutes);
        Assert.Equal(["dinner", "lunch"], r.MealTypes);
        Assert.Equal(["Rub the chicken.", "Roast it."], r.Method);
        Assert.Equal("From Test Kitchen", r.Tagline);

        Assert.Equal(6, r.Lines.Count);                 // kitchen twine dropped
        Assert.Equal([40m, 25m], r.Lines.Where(l => l.Ingredient == Catalog.Garlic).Select(l => l.Quantity!.Value)); // 1 bulb, and 5 cloves (not 5 heads)
        var byName = r.Lines.GroupBy(l => l.Ingredient?.Name ?? l.Name).ToDictionary(g => g.Key, g => g.First());
        Assert.Equal(1360.8m, byName["Whole chicken"].Quantity);
        Assert.Equal(40, byName["Garlic"].Quantity);    // 1 bulb = 1 head = 40 g
        Assert.Equal(30, byName["Soy sauce"].Quantity); // 2 tbsp
        Assert.Null(byName["Ginger"].Quantity);         // slices can't be converted
        Assert.Null(byName["Basil"].Ingredient);        // not in our list
    }

    [Fact]
    public void Plain_instructions_are_used_when_there_are_no_steps()
    {
        using var doc = JsonDocument.Parse("""{ "id": 1, "title": "X", "instructions": "<ol><li>Boil.</li><li>Serve &amp; enjoy.</li></ol>" }""");
        Assert.Equal(["Boil.", "Serve & enjoy."], SpoonacularMapper.ToDetail(doc.RootElement, Matcher).Method);
    }
}

public class CookRankingTests
{
    private static readonly RecipeDetail Adobo = Catalog.Recipe("Chicken adobo", 4, (Catalog.Chicken, 1000), (Catalog.Garlic, 30), (Catalog.SoySauce, 120));
    private static readonly RecipeDetail Sinigang = Catalog.Recipe("Sinigang", 4, (Catalog.Pork, 800), (Catalog.Radish, 200), (Catalog.Kangkong, 250));
    private static readonly RecipeDetail Pinakbet = Catalog.Recipe("Pinakbet", 4, (Catalog.Pork, 200), (Catalog.Ampalaya, 200), (Catalog.Radish, 1), (Catalog.Kangkong, 1));
    private static readonly RecipeDetail Breakfast = Catalog.Recipe("Garlic eggs", 2, (Catalog.Eggs, 2), (Catalog.Garlic, 10)) with { MealTypes = ["breakfast"] };

    private static readonly Dictionary<long, FridgeRow> Fridge =
        Catalog.Fridge((Catalog.Chicken, 1200), (Catalog.Garlic, 120), (Catalog.Pork, 1000), (Catalog.Eggs, 6));

    private static CookResults Rank(string meal = "dinner", HashSet<long>? leaveOut = null, bool showHidden = false, string? search = null) =>
        CookRanking.Rank([Adobo, Sinigang, Pinakbet, Breakfast], [], new CookQuery(meal, 4, leaveOut ?? [], showHidden, search), Fridge, null);

    [Fact]
    public void Recipes_are_grouped_into_cook_now_and_missing_a_few()
    {
        var r = Rank();
        Assert.Equal(["Chicken adobo"], r.CookNow.Select(c => c.Recipe.Name));
        Assert.Equal(["Sinigang"], r.MissingFew.Select(c => c.Recipe.Name)); // Pinakbet misses 3: left out
        Assert.Null(r.Closest);
    }

    [Fact]
    public void Only_the_chosen_meal_type_shows() =>
        Assert.Equal(["Garlic eggs"], Rank("breakfast").CookNow.Select(c => c.Recipe.Name));

    [Fact]
    public void Disliked_ingredients_hide_recipes_and_are_counted()
    {
        var hidden = Rank(leaveOut: [Catalog.Radish.Id]);
        Assert.Empty(hidden.MissingFew);
        Assert.Equal(2, hidden.HiddenByDislikes);   // Sinigang and Pinakbet

        var shown = Rank(leaveOut: [Catalog.Radish.Id], showHidden: true);
        Assert.Equal(["Sinigang"], shown.MissingFew.Select(c => c.Recipe.Name));
    }

    [Fact]
    public void Searching_by_name_also_shows_recipes_missing_more()
    {
        var r = Rank(search: "pinakbet");
        Assert.Empty(r.MissingFew);
        Assert.Equal(["Pinakbet"], r.Others.Select(c => c.Recipe.Name));
        Assert.Null(r.Closest);
        Assert.Empty(Rank().Others);   // not without a search
    }

    [Fact]
    public void Search_matches_names_and_ingredients()
    {
        Assert.Equal(["Sinigang"], Rank(search: "sini").MissingFew.Select(c => c.Recipe.Name));
        Assert.Equal(["Chicken adobo"], Rank(search: "chicken").CookNow.Select(c => c.Recipe.Name));
    }

    [Fact]
    public void When_nothing_fits_the_closest_recipe_is_suggested()
    {
        var empty = CookRanking.Rank([Pinakbet], [], new CookQuery("dinner", 4, new HashSet<long>()), Catalog.Fridge(), "Library down");
        Assert.Empty(empty.CookNow);
        Assert.Empty(empty.MissingFew);
        Assert.Equal("Pinakbet", empty.Closest?.Recipe.Name);
        Assert.Equal("Library down", empty.SpoonacularNotice);
    }

    [Fact]
    public void Meal_type_defaults_follow_manila_time()
    {
        Assert.Equal("breakfast", RecipeService.MealTypeFor(new DateTimeOffset(2026, 11, 30, 23, 0, 0, TimeSpan.Zero))); // 7 am
        Assert.Equal("lunch", RecipeService.MealTypeFor(new DateTimeOffset(2026, 11, 30, 4, 0, 0, TimeSpan.Zero)));      // noon
        Assert.Equal("dinner", RecipeService.MealTypeFor(new DateTimeOffset(2026, 11, 30, 11, 0, 0, TimeSpan.Zero)));    // 7 pm
    }
}

public class CookedSummaryTests
{
    [Fact]
    public void Used_lines_show_the_name_and_a_minus_amount_in_friendly_units()
    {
        var (lines, more) = RecipeMath.UsedSummary([new(Catalog.Chicken, 500, 0), new(Catalog.Garlic, 40, 80), new(Catalog.Eggs, 2, 4)]);
        Assert.Equal([("Chicken, cut up", "−500 g"), ("Garlic", "−" + UnitService.Format(40, Catalog.Garlic)), ("Eggs", "−2 pc")], lines);
        Assert.Contains("1 head", lines[1].Amount);
        Assert.Null(more);
    }

    [Fact]
    public void Long_lists_are_cut_short_with_a_count_of_the_rest()
    {
        var used = Catalog.All.Where(i => !i.IsStaple).Take(8).Select(i => new Deduction(i, 1, 0)).ToList();
        var (lines, more) = RecipeMath.UsedSummary(used);
        Assert.Equal(5, lines.Count);
        Assert.Equal("and 3 more", more);

        Assert.Equal(6, RecipeMath.UsedSummary(used.Take(6).ToList()).Lines.Count);   // exactly the limit: all shown
    }

    [Fact]
    public void Nothing_used_means_no_lines() =>
        Assert.Empty(RecipeMath.UsedSummary([new(Catalog.Chicken, 0, 100)]).Lines);
}
