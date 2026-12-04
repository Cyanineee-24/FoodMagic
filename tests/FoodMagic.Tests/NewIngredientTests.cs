using FoodMagic.Models;
using FoodMagic.Services;

namespace FoodMagic.Tests;

public class NewIngredientTests
{
    [Theory]
    [InlineData("  pasta   sauce ", "Pasta sauce")]
    [InlineData("quezo de bola", "Quezo de bola")]
    [InlineData("", "")]
    public void Names_are_tidied(string typed, string expected) => Assert.Equal(expected, NewIngredientRules.CleanName(typed));

    [Fact]
    public void A_valid_ingredient_with_a_price_per_kg()
    {
        var (value, errors) = NewIngredientRules.Validate(new NewIngredientForm { Name = "pasta sauce", Category = "Pantry", BaseUnit = "g", PriceText = "₱85", PerQuantity = 1000 });
        Assert.Empty(errors);
        Assert.Equal(new NewIngredient("Pasta sauce", "Pantry", "g", 85m, 1000m), value);
    }

    [Fact]
    public void The_price_is_optional()
    {
        var (value, _) = NewIngredientRules.Validate(new NewIngredientForm { Name = "Quezo de bola", Category = "Dairy and eggs", BaseUnit = "pc" });
        Assert.Equal(new NewIngredient("Quezo de bola", "Dairy and eggs", "pc", null, null), value);
    }

    [Fact]
    public void A_per_amount_that_does_not_fit_the_unit_falls_back_to_the_first_choice()
    {
        // Switching from grams (per 1 kg) to pieces: per 1000 pieces makes no sense, so it becomes per 1 pc.
        var (value, _) = NewIngredientRules.Validate(new NewIngredientForm { Name = "Siopao", Category = "Pantry", BaseUnit = "pc", PriceText = "35", PerQuantity = 1000 });
        Assert.Equal(1m, value!.PerQuantity);
    }

    [Theory]
    [InlineData("x", "Pantry", "g", "", "name")]
    [InlineData("Pasta sauce", "Snacks", "g", "", "category")]
    [InlineData("Pasta sauce", "Pantry", "kg", "", "unit")]
    [InlineData("Pasta sauce", "Pantry", "g", "lots", "price")]
    [InlineData("Pasta sauce", "Pantry", "g", "-5", "price")]
    public void Bad_input_is_refused(string name, string category, string unit, string price, string field)
    {
        var (value, errors) = NewIngredientRules.Validate(new NewIngredientForm { Name = name, Category = category, BaseUnit = unit, PriceText = price });
        Assert.Null(value);
        Assert.True(errors.ContainsKey(field));
    }

    [Fact]
    public void An_existing_name_is_found_whatever_the_capitals()
    {
        var catalog = new[] { new Ingredient { Id = 1, Name = "Spaghetti (pasta)" }, new Ingredient { Id = 2, Name = "Ham" } };
        Assert.Equal(2, NewIngredientRules.Existing("  HAM ", catalog)!.Id);
        Assert.Null(NewIngredientRules.Existing("Pasta sauce", catalog));
    }

    [Fact]
    public void Price_choices_follow_the_unit()
    {
        Assert.Equal(["1 kg", "500 g", "250 g"], NewIngredientRules.PriceUnitsFor("g").Select(u => u.Label));
        Assert.Equal(["1 L", "500 ml"], NewIngredientRules.PriceUnitsFor("ml").Select(u => u.Label));
        Assert.Equal(["1 pc"], NewIngredientRules.PriceUnitsFor("pc").Select(u => u.Label));
    }
}

public class SynonymMatchTests
{
    private static long id;
    private static Ingredient I(string name, Guid? household = null) => new() { Id = ++id, Name = name, BaseUnit = "g", HouseholdId = household };

    private static readonly Ingredient Spaghetti = I("Spaghetti (pasta)"), Macaroni = I("Elbow macaroni"), TomatoSauce = I("Tomato sauce"),
        Ketchup = I("Tomato ketchup"), BananaKetchup = I("Banana ketchup"), Bread = I("Loaf bread"), Cream = I("All-purpose cream"),
        Cheese = I("Cheese"), Parmesan = I("Parmesan cheese"), Sardines = I("Canned sardines"), Tuna = I("Canned tuna"),
        Hotdog = I("Hotdog"), Olive = I("Olive oil"), Oil = I("Cooking oil"), Calamansi = I("Calamansi");

    private static readonly IngredientMatcher Matcher = new([Spaghetti, Macaroni, TomatoSauce, Ketchup, BananaKetchup, Bread, Cream,
        Cheese, Parmesan, Sardines, Tuna, Hotdog, Olive, Oil, Calamansi]);

    [Theory]
    [InlineData("pasta", "Spaghetti (pasta)")]
    [InlineData("spaghetti", "Spaghetti (pasta)")]
    [InlineData("penne", "Spaghetti (pasta)")]
    [InlineData("penne pasta", "Spaghetti (pasta)")]
    [InlineData("whole wheat spaghetti", "Spaghetti (pasta)")]
    [InlineData("macaroni", "Elbow macaroni")]
    [InlineData("elbow macaroni", "Elbow macaroni")]
    [InlineData("pasta sauce", "Tomato sauce")]          // not pasta
    [InlineData("marinara sauce", "Tomato sauce")]
    [InlineData("ketchup", "Tomato ketchup")]
    [InlineData("bread", "Loaf bread")]
    [InlineData("heavy cream", "All-purpose cream")]
    [InlineData("cheddar cheese", "Cheese")]
    [InlineData("parmesan", "Parmesan cheese")]
    [InlineData("grated parmesan cheese", "Parmesan cheese")]
    [InlineData("sardines", "Canned sardines")]
    [InlineData("tuna", "Canned tuna")]
    [InlineData("hot dogs", "Hotdog")]
    [InlineData("olive oil", "Olive oil")]              // the real ingredient wins over the old "olive oil = cooking oil" alias
    [InlineData("vegetable oil", "Cooking oil")]
    [InlineData("lime juice", "Calamansi")]
    public void Synonyms(string spoonacularName, string expected) => Assert.Equal(expected, Matcher.Match(null, spoonacularName)?.Name);

    [Fact]
    public void Before_migration_014_pasta_still_finds_plain_spaghetti()
    {
        var old = new IngredientMatcher([I("Spaghetti"), I("Banana ketchup")]);
        Assert.Equal("Spaghetti", old.Match(null, "penne")?.Name);
        Assert.Equal("Spaghetti", old.Match(null, "macaroni")?.Name);
        Assert.Equal("Banana ketchup", old.Match(null, "ketchup")?.Name);
    }

    [Fact]
    public void A_households_own_ingredient_matches_by_its_name_but_is_never_an_alias_target()
    {
        var household = Guid.NewGuid();
        var own = I("Pasta sauce", household);
        var matcher = new IngredientMatcher([own, I("Tomato sauce")]);
        Assert.Equal("Pasta sauce", matcher.Match(null, "pasta sauce")?.Name);   // its own exact name wins
        var ownHam = I("Ham", household);
        Assert.Null(new IngredientMatcher([ownHam]).Match(null, "bread"));          // aliases only point at built-ins
    }
}
