using FoodMagic.Models;
using FoodMagic.Services;

namespace FoodMagic.Tests;

public class UnitServiceTests
{
    private static Ingredient Grams(string name = "Chicken thigh") => new() { Name = name, BaseUnit = "g" };
    private static Ingredient Garlic() => new() { Name = "Garlic", BaseUnit = "g", DisplayUnit = "head", GramsPerDisplayUnit = 40 };
    private static Ingredient Eggs() => new() { Name = "Eggs", BaseUnit = "pc" };

    [Theory]
    [InlineData(1200, "1.2 kg")]
    [InlineData(1000, "1 kg")]
    [InlineData(1234, "1,234 g")]   // kg would need 3 decimals: keep the exact grams
    [InlineData(999, "999 g")]
    [InlineData(0, "0 g")]
    [InlineData(12.5, "12.5 g")]
    [InlineData(0.333, "0.33 g")]
    public void Plain_amounts_keep_the_base_unit(decimal q, string expected) =>
        Assert.Equal(expected, UnitService.Format(q, Grams()));

    [Theory]
    [InlineData(120, "3 heads")]
    [InlineData(40, "1 head")]
    [InlineData(100, "2½ heads")]
    [InlineData(130, "130 g (about 3 heads)")]   // not a whole or half head: keep the grams, say roughly how many
    [InlineData(20, "20 g")]     // less than one head
    public void Friendly_units_only_when_they_fit(decimal q, string expected) =>
        Assert.Equal(expected, UnitService.Format(q, Garlic()));

    // Garlic as migration 010 seeds it: head 40 g, clove 5 g, kg.
    private static Ingredient SeededGarlic() => new()
    {
        Name = "Garlic", BaseUnit = "g", DisplayUnit = "head", GramsPerDisplayUnit = 40,
        Units = [new("kg", 1000), new("head", 40), new("clove", 5)],
    };

    [Fact]
    public void Options_list_the_base_unit_first_then_smallest_to_biggest()
    {
        var names = UnitService.Options(SeededGarlic()).Select(o => o.Name);
        Assert.Equal(["g", "clove", "head", "kg"], names);
    }

    [Fact]
    public void Options_fall_back_to_kg_l_and_the_display_unit_when_the_table_is_not_loaded()
    {
        Assert.Equal(["g", "head", "kg"], UnitService.Options(Garlic()).Select(o => o.Name));
        Assert.Equal(["ml", "L"], UnitService.Options(new Ingredient { BaseUnit = "ml" }).Select(o => o.Name));
        Assert.Equal(["pc"], UnitService.Options(Eggs()).Select(o => o.Name));
        var onion = new Ingredient { Name = "White onion", BaseUnit = "g", DisplayUnit = "pc", GramsPerDisplayUnit = 150 };
        Assert.Contains(UnitService.Options(onion), o => o is { Name: "piece", Factor: 150 });
    }

    [Fact]
    public void An_empty_units_list_still_offers_the_base_unit()
    {
        Assert.Equal(["pc"], UnitService.Options(new Ingredient { BaseUnit = "pc", Units = [] }).Select(o => o.Name));
    }

    [Theory]
    [InlineData(2.5, "kg", 2500)]
    [InlineData(3, "head", 120)]
    [InlineData(4, "clove", 20)]
    [InlineData(250, "g", 250)]
    [InlineData(1, "nonsense", 1)]   // unknown unit: treated as the base unit
    public void Amounts_convert_to_the_base_unit(decimal typed, string unit, decimal expected) =>
        Assert.Equal(expected, UnitService.ToBase(typed, UnitService.Option(SeededGarlic(), unit)));

    [Fact]
    public void Conversions_round_to_two_decimals()
    {
        Assert.Equal(16.67m, UnitService.ToBase(1.111m, new UnitOption("tbsp", 15)));
    }

    [Theory]
    [InlineData(130, "130 g (about 3 heads)")]
    [InlineData(120, "3 heads")]
    [InlineData(20, "20 g (4 cloves)")]
    [InlineData(22, "22 g (about 4 cloves)")]
    [InlineData(2000, "2 kg")]                 // 50 heads is too many to count
    [InlineData(800, "20 heads")]
    [InlineData(3, "3 g")]
    public void Friendly_display_uses_the_seeded_units(decimal q, string expected) =>
        Assert.Equal(expected, UnitService.Format(q, SeededGarlic()));

    [Fact]
    public void Display_of_other_ingredients()
    {
        var onion = new Ingredient { Name = "White onion", BaseUnit = "g", DisplayUnit = "pc", GramsPerDisplayUnit = 150, Units = [new("kg", 1000), new("piece", 150)] };
        Assert.Equal("2 pieces", UnitService.Format(300, onion));
        Assert.Equal("1 kg (about 7 pieces)", UnitService.Format(1000, onion));
        var oil = new Ingredient { Name = "Cooking oil", BaseUnit = "ml", Units = [new("L", 1000), new("tbsp", 15), new("cup", 240)] };
        Assert.Equal("1.5 L", UnitService.Format(1500, oil));     // spoons and cups are not used to describe amounts
        Assert.Equal("45 ml", UnitService.Format(45, oil));
    }

    [Theory]
    [InlineData("1,500", "g", "kg", "1.5")]
    [InlineData("1234", "g", "kg", "1.234")]
    [InlineData("130", "g", "head", "3.25")]
    [InlineData("2", "kg", "g", "2,000")]
    [InlineData("abc", "g", "kg", "abc")]
    public void Changing_the_unit_keeps_the_same_amount(string text, string from, string to, string expected)
    {
        var g = SeededGarlic();
        Assert.Equal(expected, UnitService.Reexpress(text, UnitService.Option(g, from), UnitService.Option(g, to)));
    }

    [Fact]
    public void Base_hint_only_for_other_units()
    {
        var g = SeededGarlic();
        Assert.Equal("= 2,500 g", UnitService.BaseHint("2.5", UnitService.Option(g, "kg"), g));
        Assert.Null(UnitService.BaseHint("250", UnitService.Option(g, "g"), g));
        Assert.Null(UnitService.BaseHint("", UnitService.Option(g, "kg"), g));
    }

    [Fact]
    public void Option_labels_show_the_conversion()
    {
        var g = SeededGarlic();
        Assert.Equal(["g", "clove (5 g)", "head (40 g)", "kg"], UnitService.Options(g).Select(o => UnitService.OptionLabel(o, g)));
    }

    [Fact]
    public void Steps_follow_the_chosen_unit()
    {
        var g = SeededGarlic();
        Assert.Equal(40, UnitService.StepIn(UnitService.Option(g, "g"), g));
        Assert.Equal(0.5m, UnitService.StepIn(UnitService.Option(g, "kg"), g));
        Assert.Equal(1, UnitService.StepIn(UnitService.Option(g, "clove"), g));
        Assert.Equal("1 clove", UnitService.StepLabelIn(UnitService.Option(g, "clove"), g));
    }

    private static Ingredient SeededEggs() => new() { Name = "Eggs", BaseUnit = "pc", Units = [new("dozen", 12), new("tray", 30)] };

    [Theory]
    [InlineData(18, "18 pc (1½ dozen)")]
    [InlineData(12, "12 pc (1 dozen)")]
    [InlineData(24, "24 pc (2 dozen)")]
    [InlineData(30, "30 pc (1 tray)")]
    [InlineData(40, "40 pc (about 1 tray)")]
    [InlineData(6, "6 pc")]
    public void Eggs_read_in_dozens_and_trays(decimal q, string expected) =>
        Assert.Equal(expected, UnitService.Format(q, SeededEggs()));

    [Fact]
    public void Eggs_can_be_entered_by_the_dozen_and_tray()
    {
        var eggs = SeededEggs();
        Assert.Equal(["pc", "dozen", "tray"], UnitService.Options(eggs).Select(o => o.Name));
        Assert.Equal(60, UnitService.ToBase(2, UnitService.Option(eggs, "tray")));
        Assert.Equal(["1 pc", "1 dozen (12 pc)", "1 tray (30 pc)"], PriceUnits.For(eggs, null).Select(u => u.Label));
    }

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
