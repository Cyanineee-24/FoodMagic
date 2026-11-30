using FoodMagic.Models;
using FoodMagic.Services;

namespace FoodMagic.Tests;

public class UnitServiceTests
{
    private static Ingredient Grams(string name = "Chicken thigh") => new() { Name = name, BaseUnit = "g" };
    private static Ingredient Garlic() => new() { Name = "Garlic", BaseUnit = "g", DisplayUnit = "head", GramsPerDisplayUnit = 40 };
    private static Ingredient Eggs() => new() { Name = "Eggs", BaseUnit = "pc" };

    [Theory]
    [InlineData(1200, "1,200 g")]
    [InlineData(0, "0 g")]
    [InlineData(12.5, "12.5 g")]
    [InlineData(0.333, "0.33 g")]
    public void Plain_amounts_keep_the_base_unit(decimal q, string expected) =>
        Assert.Equal(expected, UnitService.Format(q, Grams()));

    [Theory]
    [InlineData(120, "3 heads")]
    [InlineData(40, "1 head")]
    [InlineData(100, "2½ heads")]
    [InlineData(130, "130 g")]   // not a whole or half head: don't round it away
    [InlineData(20, "20 g")]     // less than one head
    public void Friendly_units_only_when_they_fit(decimal q, string expected) =>
        Assert.Equal(expected, UnitService.Format(q, Garlic()));

    [Fact]
    public void Pieces_are_never_pluralised()
    {
        Assert.Equal("6 pc", UnitService.Format(6, Eggs()));
    }

    [Fact]
    public void Loaves_pluralise_properly()
    {
        var bread = new Ingredient { Name = "Loaf bread", BaseUnit = "g", DisplayUnit = "loaf", GramsPerDisplayUnit = 600 };
        Assert.Equal("2 loaves", UnitService.Format(1200, bread));
    }

    [Fact]
    public void Steps_follow_the_unit()
    {
        Assert.Equal(100, UnitService.StepFor(Grams()));
        Assert.Equal(1, UnitService.StepFor(Eggs()));
        Assert.Equal(40, UnitService.StepFor(Garlic()));
        Assert.Equal("40 g (1 head)", UnitService.StepLabel(Garlic()));
        Assert.Equal("100 g", UnitService.StepLabel(Grams()));
    }

    [Theory]
    [InlineData("250", 250.0)]
    [InlineData("1,200", 1200.0)]
    [InlineData(" 2.5 ", 2.5)]
    [InlineData("abc", null)]
    [InlineData("", null)]
    [InlineData("-3", null)]
    public void Amounts_are_parsed(string text, double? expected) =>
        Assert.Equal(expected is null ? null : (decimal)expected.Value, UnitService.ParseAmount(text));
}

public class IngredientSearchTests
{
    private static readonly Ingredient[] All =
    [
        new() { Id = 1, Name = "Kangkong" },
        new() { Id = 2, Name = "Pechay (bok choy)" },
        new() { Id = 3, Name = "Sitaw (string beans)" },
        new() { Id = 4, Name = "Baguio beans" },
        new() { Id = 5, Name = "Siling labuyo (bird's eye chili)" },
        new() { Id = 6, Name = "Chicken thigh" },
        new() { Id = 7, Name = "Chicken liver" },
        new() { Id = 8, Name = "Pork liver" },
    ];

    private static List<string> Names(string text) => IngredientCatalog.Search(All, text).Select(i => i.Name).ToList();

    [Fact]
    public void Finds_by_the_start_of_a_name() => Assert.Equal(["Kangkong"], Names("kang"));

    [Fact]
    public void Finds_the_english_name_in_brackets() => Assert.Equal(["Pechay (bok choy)"], Names("bok"));

    [Fact]
    public void Names_starting_with_the_text_come_first()
    {
        Assert.Equal(["Pork liver", "Chicken liver"], Names("liver").OrderBy(n => n).Reverse().ToList());
        Assert.Equal("Baguio beans", Names("beans")[0]);   // a word starting with "beans" beats a match inside brackets
    }

    [Fact]
    public void Every_word_must_match() => Assert.Equal(["Chicken liver"], Names("chicken liv"));

    [Fact]
    public void Apostrophes_and_odd_characters_are_safe() => Assert.Equal(["Siling labuyo (bird's eye chili)"], Names("bird's"));

    [Fact]
    public void Nothing_typed_means_no_results() => Assert.Empty(Names("  "));
}

public class FridgeViewTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 4, 0, 0, TimeSpan.Zero); // 12:00 noon in Manila

    private static FridgeRow Row(string name, string category, decimal q, DateTimeOffset at, bool staple = false, bool? over = null, string? by = null) =>
        new(new Ingredient { Id = name.GetHashCode(), Name = name, Category = category, IsStaple = staple, BaseUnit = "g" }, q, over, at, by);

    private static readonly List<FridgeRow> Rows =
    [
        Row("Chicken thigh", "Meat and fish", 1200, Now.AddHours(-1), by: "Ben Santos"),
        Row("Rice", "Pantry", 2000, Now.AddDays(-2)),
        Row("Eggs", "Dairy and eggs", 6, Now.AddDays(-2)),
        Row("Eggplant", "Produce", 3, Now.AddDays(-3)),
        Row("Garlic", "Produce", 120, Now.AddDays(-3)),
        Row("Soy sauce", "Pantry", 350, Now.AddDays(-10), staple: true),
    ];

    [Fact]
    public void Categories_follow_the_app_order_with_counts()
    {
        var chips = FridgeView.CategoryCounts(Rows);
        Assert.Equal(["Meat and fish", "Produce", "Pantry", "Dairy and eggs"], chips.Select(c => c.Category));
        Assert.Equal([1, 2, 2, 1], chips.Select(c => c.Count));
    }

    [Fact]
    public void Filter_by_category_and_search()
    {
        Assert.Equal(2, FridgeView.Filter(Rows, "Produce", null).Count);
        Assert.Equal(["Garlic"], FridgeView.Filter(Rows, "Produce", "gar").Select(r => r.Name));
        Assert.Equal(["Eggs", "Eggplant"], FridgeView.Filter(Rows, null, "egg").Select(r => r.Name));
        Assert.Empty(FridgeView.Filter(Rows, "Pantry", "garlic"));
    }

    [Fact]
    public void Staple_override_is_only_stored_when_it_differs()
    {
        var soy = new Ingredient { IsStaple = true };
        var rice = new Ingredient { IsStaple = false };
        Assert.Null(FridgeView.StapleOverride(true, soy));
        Assert.False(FridgeView.StapleOverride(false, soy));
        Assert.True(FridgeView.StapleOverride(true, rice));
        Assert.Null(FridgeView.StapleOverride(false, rice));
    }

    [Fact]
    public void A_row_uses_its_override_before_the_default()
    {
        Assert.True(Row("Soy sauce", "Pantry", 1, Now, staple: true).IsStaple);
        Assert.False(Row("Soy sauce", "Pantry", 1, Now, staple: true, over: false).IsStaple);
        Assert.True(Row("Rice", "Pantry", 1, Now, staple: false, over: true).IsStaple);
    }

    [Fact]
    public void Updated_labels_use_manila_days()
    {
        Assert.Equal("Today", FridgeView.UpdatedLabel(Now.AddHours(-1), Now));
        Assert.Equal("Yesterday", FridgeView.UpdatedLabel(Now.AddDays(-1), Now));
        Assert.Equal("Nov 27", FridgeView.UpdatedLabel(Now.AddDays(-3), Now));
        // 11 pm UTC on the 29th is already 7 am on the 30th in Manila
        Assert.Equal("Today", FridgeView.UpdatedLabel(new DateTimeOffset(2026, 11, 29, 23, 0, 0, TimeSpan.Zero), Now));
    }

    [Fact]
    public void Summary_names_the_last_person_and_time()
    {
        Assert.Equal("6 ingredients · updated by Ben today, 11:00 AM", FridgeView.Summary(Rows, Now));
        Assert.Equal("1 ingredient · updated on Nov 27", FridgeView.Summary([Row("Rice", "Pantry", 1, Now.AddDays(-3))], Now));
    }

    [Fact]
    public void Join_skips_unknown_ingredients_and_sorts_newest_first()
    {
        var garlic = new Ingredient { Id = 1, Name = "Garlic" };
        var rice = new Ingredient { Id = 2, Name = "Rice" };
        var ben = Guid.NewGuid();
        var items = new[]
        {
            new FridgeItem { IngredientId = 2, Quantity = 1000, UpdatedAt = Now.AddDays(-1) },
            new FridgeItem { IngredientId = 1, Quantity = 40, UpdatedAt = Now, UpdatedBy = ben },
            new FridgeItem { IngredientId = 99, Quantity = 1, UpdatedAt = Now },
        };

        var rows = FridgeView.Join(items, new Dictionary<long, Ingredient> { [1] = garlic, [2] = rice }, new Dictionary<Guid, string> { [ben] = "Ben" });

        Assert.Equal(["Garlic", "Rice"], rows.Select(r => r.Name));
        Assert.Equal("Ben", rows[0].UpdatedByName);
        Assert.Null(rows[1].UpdatedByName);
    }
}
