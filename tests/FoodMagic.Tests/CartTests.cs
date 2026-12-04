using FoodMagic.Models;
using FoodMagic.Services;

namespace FoodMagic.Tests;

public class CartTests
{
    private static GroceryTicketItem Item(long id, decimal needed, string status = "pending", bool included = true) =>
        new() { Id = id, IngredientId = id, QuantityNeeded = needed, Status = status, Included = included, PricePhp = 10 };

    private static readonly List<GroceryTicketItem> Items =
    [
        Item(1, 750),
        Item(2, 250),
        Item(3, 1, "bought"),
        Item(4, 100, included: false),
    ];

    [Fact]
    public void Items_left_off_the_list_are_not_part_of_check_in() =>
        Assert.Equal([1L, 2, 3], CartMath.CartItems(Items).Select(i => i.Id));

    [Fact]
    public void Progress_counts_checked_in_and_decided_items()
    {
        var items = CartMath.CartItems(Items);
        Assert.Equal((1, 3), CartMath.Progress(items, new Dictionary<long, CartChoice>()));
        Assert.Equal((2, 3), CartMath.Progress(items, new Dictionary<long, CartChoice> { [1] = new() { Status = "bought" }, [2] = new() }));
    }

    [Fact]
    public void Bought_needs_an_amount_and_not_bought_does_not()
    {
        var items = CartMath.CartItems(Items);
        var choices = new Dictionary<long, CartChoice>
        {
            [1] = new() { Status = "bought", AmountText = "750" },
            [2] = new() { Status = "not_bought", AmountText = "" },
            [3] = new() { Status = "bought", AmountText = "5" },   // already checked in: ignored
        };

        var (send, errors) = CartMath.Validate(items, choices);

        Assert.Empty(errors);
        Assert.Equal([(1L, "bought", (decimal?)750m), (2L, "not_bought", null)], send);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("abc")]
    [InlineData("2000000")]
    public void A_bad_bought_amount_is_an_error_under_that_item(string amount)
    {
        var (send, errors) = CartMath.Validate(CartMath.CartItems(Items), new Dictionary<long, CartChoice> { [1] = new() { Status = "bought", AmountText = amount } });

        Assert.Empty(send);
        Assert.True(errors.ContainsKey(1));
    }

    [Fact]
    public void Undecided_items_wait_for_later() =>
        Assert.Empty(CartMath.Validate(CartMath.CartItems(Items), new Dictionary<long, CartChoice> { [1] = new() { AmountText = "750" } }).ToSend);

    [Fact]
    public void Packaged_amounts_get_a_friendly_hint()
    {
        var mix = new Ingredient { Name = "Sinigang mix", BaseUnit = "g", DisplayUnit = "pack", GramsPerDisplayUnit = 22 };
        var malunggay = new Ingredient { Name = "Malunggay", BaseUnit = "g", DisplayUnit = "bundle", GramsPerDisplayUnit = 100 };
        Assert.Equal("2 packs", CartMath.FriendlyHint("44", mix));
        Assert.Equal("1 bundle", CartMath.FriendlyHint("100", malunggay));
        Assert.Equal("about 1 pack", CartMath.FriendlyHint("30", mix));                  // not a whole or half pack: roughly
        Assert.Null(CartMath.FriendlyHint("700", new Ingredient { BaseUnit = "g" }));     // nothing friendlier
        Assert.Null(CartMath.FriendlyHint("abc", mix));
    }

    [Fact]
    public void Hints_for_amounts_typed_in_other_units()
    {
        var garlic = new Ingredient { Name = "Garlic", BaseUnit = "g", DisplayUnit = "head", GramsPerDisplayUnit = 40, Units = [new("kg", 1000), new("head", 40), new("clove", 5)] };
        Assert.Equal("120 g", CartMath.FriendlyHint("3", garlic, new UnitOption("head", 40)));
        Assert.Equal("1.5 kg", CartMath.FriendlyHint("1500", garlic));
        Assert.Equal("about 3 heads", CartMath.FriendlyHint("130", garlic));
    }

    [Fact]
    public void Bought_amounts_are_sent_in_the_base_unit()
    {
        var item = new GroceryTicketItem { Id = 1, Included = true, Status = "pending", QuantityNeeded = 500 };
        var choices = new Dictionary<long, CartChoice>
        {
            [1] = new() { Status = "bought", AmountText = "1.5", Unit = new UnitOption("kg", 1000) },
        };
        var (send, errors) = CartMath.Validate([item], choices);
        Assert.Empty(errors);
        Assert.Equal(1500m, send.Single().Amount);
    }

    [Fact]
    public void Too_big_is_checked_after_converting()
    {
        var item = new GroceryTicketItem { Id = 1, Included = true, Status = "pending", QuantityNeeded = 500 };
        var choices = new Dictionary<long, CartChoice>
        {
            [1] = new() { Status = "bought", AmountText = "2000", Unit = new UnitOption("kg", 1000) },
        };
        Assert.Contains(1L, CartMath.Validate([item], choices).Errors.Keys);
    }

    [Fact]
    public void Difference_from_what_was_needed()
    {
        var kangkong = new Ingredient { Name = "Kangkong", BaseUnit = "g" };
        Assert.Equal("50 g less than needed", CartMath.Difference(250, 200, kangkong));
        Assert.Equal("100 g more than needed", CartMath.Difference(250, 350, kangkong));
        Assert.Null(CartMath.Difference(250, 250, kangkong));
        Assert.Null(CartMath.Difference(250, null, kangkong));
    }
}

public class DashboardTextTests
{
    [Theory]
    [InlineData(23, "umaga")]     // 7 am in Manila (UTC+8)
    [InlineData(2, "umaga")]      // 10 am
    [InlineData(3, "tanghali")]   // 11 am
    [InlineData(4, "tanghali")]   // noon
    [InlineData(7, "hapon")]      // 3 pm
    [InlineData(11, "gabi")]      // 7 pm
    [InlineData(17, "gabi")]      // 1 am
    public void Greeting_follows_manila_time(int utcHour, string expected)
    {
        var now = new DateTimeOffset(2026, 11, 30, utcHour, 0, 0, TimeSpan.Zero);
        Assert.Equal($"Magandang {expected}, Ana", DashboardText.Greeting(now, "Ana"));
    }

    [Fact]
    public void Fridge_line_counts_what_is_at_home()
    {
        var now = new DateTimeOffset(2026, 11, 30, 4, 0, 0, TimeSpan.Zero);
        var rows = new List<FridgeRow>
        {
            new(new Ingredient { Id = 1, Name = "Rice" }, 2000, null, now.AddHours(-1), "Ben Santos"),
            new(new Ingredient { Id = 2, Name = "Eggs" }, 0, null, now.AddDays(-3), null),   // ran out: not counted
        };

        Assert.Equal("1 ingredient at home. Last updated by Ben today.", DashboardText.FridgeLine(rows, now));
        Assert.Equal("Nothing in the fridge yet. Add what you have.", DashboardText.FridgeLine([], now));
    }

    [Fact]
    public void Recipe_facts_add_prep_and_cook_time()
    {
        var adobo = new RecipeDetail { Key = new RecipeKey(RecipeSource.Own, 1), Name = "Chicken adobo", PrepMinutes = 10, CookMinutes = 45, Servings = 4, Difficulty = "Easy" };
        Assert.Equal("55 min · Serves 4 · Easy", DashboardText.RecipeFacts(adobo));
        Assert.Equal("Serves 2", DashboardText.RecipeFacts(adobo with { PrepMinutes = null, CookMinutes = null, Servings = 2, Difficulty = null }));
    }

    [Fact]
    public void Card_facts_show_the_people_being_cooked_for()
    {
        var pancit = new RecipeDetail { Key = new RecipeKey(RecipeSource.Own, 5), Name = "Pancit canton", PrepMinutes = 20, CookMinutes = 25, Servings = 6, Difficulty = "Medium" };
        Assert.Equal(["Prep 20 min", "Cook 25 min", "Serves 4", "Medium"], RecipeLook.Facts(pancit, 4));
        Assert.Contains("Serves 6", RecipeLook.Facts(pancit));
    }
}
