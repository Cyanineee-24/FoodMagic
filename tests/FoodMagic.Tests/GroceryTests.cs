using FoodMagic.Models;
using FoodMagic.Services;

namespace FoodMagic.Tests;

public class GroceryPricingTests
{
    private static EffectivePrice Price(decimal php, decimal per, string label, PriceSource source = PriceSource.DaMarket) =>
        new(1, php, per, label, source, null);

    [Theory]
    [InlineData("1 kg", true)]
    [InlineData("250 g", true)]
    [InlineData("1 kg (well-milled)", true)]
    [InlineData("15 pc (about 250 g)", true)]
    [InlineData("1 pc (about 100 g)", true)]
    [InlineData("1 piece", true)]
    [InlineData("22 g pack", false)]
    [InlineData("155 g can", false)]
    [InlineData("1 L bottle", false)]
    [InlineData("1 bundle", false)]
    [InlineData("1 ear", false)]
    [InlineData("100 g pack", false)]
    public void Loose_or_packed(string label, bool loose) => Assert.Equal(loose, GroceryMath.IsSoldLoose(label));

    [Fact]
    public void Loose_food_is_priced_for_the_exact_amount_rounded_up_to_the_peso()
    {
        var (qty, price) = GroceryMath.PriceFor(750, Price(368.86m, 1000, "1 kg"));
        Assert.Equal(750, qty);
        Assert.Equal(277, price);   // 0.75 × 368.86 = 276.645 → ₱277
    }

    [Fact]
    public void Packs_round_up_to_whole_packs()
    {
        var (qty, price) = GroceryMath.PriceFor(44.01m, Price(25, 22, "1 pack", PriceSource.DtiSrp));
        Assert.Equal(66, qty);      // 3 packs of 22 g
        Assert.Equal(75, price);

        Assert.Equal((155m, 20.50m), GroceryMath.PriceFor(100, Price(20.50m, 155, "155 g can", PriceSource.DtiSrp)));
    }

    [Fact]
    public void Packaged_dti_goods_are_whole_packs_even_when_labelled_by_weight()
    {
        var noodles = Price(95, 500, "500 g", PriceSource.DtiSrp);
        Assert.False(GroceryMath.IsSoldLoose(noodles));
        Assert.Equal((500m, 95m), GroceryMath.PriceFor(340, noodles));

        // A household price on a DTI item still buys whole packs; on a DA item it stays loose.
        var dtiDefault = new DefaultPrice { PricePhp = 95, PerQuantity = 500, PerLabel = "500 g", Source = "DTI_SRP" };
        Assert.False(GroceryMath.IsSoldLoose(new EffectivePrice(1, 90, 500, "500 g", PriceSource.Household, dtiDefault)));
        var daDefault = new DefaultPrice { PricePhp = 440, PerQuantity = 1000, PerLabel = "1 kg", Source = "DA_MARKET" };
        Assert.True(GroceryMath.IsSoldLoose(new EffectivePrice(1, 420, 1000, "1 kg", PriceSource.Household, daDefault)));
    }

    [Fact]
    public void No_price_means_zero_cost_but_the_amount_is_kept()
    {
        Assert.Equal((800m, 0m), GroceryMath.PriceFor(800, null));
        Assert.Equal((0m, 0m), GroceryMath.PriceFor(0, Price(10, 1000, "1 kg")));
    }

    [Theory]
    [InlineData(133.33, "g", 140)]
    [InlineData(66.67, "g", 70)]
    [InlineData(750, "g", 750)]
    [InlineData(1333.33, "g", 1350)]
    [InlineData(2.25, "pc", 3)]
    [InlineData(29.5, "ml", 30)]
    public void Shopping_amounts_are_ones_you_can_ask_for(decimal amount, string unit, decimal expected) =>
        Assert.Equal(expected, GroceryMath.ShoppingAmount(amount, unit));

    [Fact]
    public void Budget_bar_and_left()
    {
        Assert.Equal(83, GroceryMath.BarPercent(1500, 1240));
        Assert.Equal(100, GroceryMath.BarPercent(1500, 1640));   // capped
        Assert.Equal(-140, GroceryMath.Left(1500, 1640));
        Assert.Equal(0, GroceryMath.BarPercent(0, 0));
    }

    [Theory]
    [InlineData("bought", 500, 500.0, 140, 140)]
    [InlineData("bought", 4, 3.0, 60, 45)]       // bought 3 of 4 eggplant
    [InlineData("bought", 6, 12.0, 50, 100)]     // bought double
    [InlineData("bought", 6, null, 50, 50)]      // no amount recorded: as planned
    [InlineData("not_bought", 100, null, 40, 0)]
    [InlineData("pending", 100, null, 40, 0)]
    public void Spent_follows_what_was_bought(string status, decimal needed, double? bought, decimal planned, decimal expected)
    {
        var item = new GroceryTicketItem { Status = status, QuantityNeeded = needed, QuantityBought = bought is null ? null : (decimal)bought, PricePhp = planned };
        Assert.Equal(expected, GroceryMath.SpentFor(item));
    }
}

public class GroceryListTests
{
    // Prices per ingredient id, shaped like the seed: chicken/pork per kg (loose), bay leaves a pack of 20.
    private static readonly Dictionary<long, EffectivePrice> Prices = new()
    {
        [Catalog.Chicken.Id] = new(Catalog.Chicken.Id, 200, 1000, "1 kg", PriceSource.DaMarket, null),
        [Catalog.Pork.Id] = new(Catalog.Pork.Id, 400, 1000, "1 kg", PriceSource.DaMarket, null),
        [Catalog.Garlic.Id] = new(Catalog.Garlic.Id, 140, 1000, "1 kg", PriceSource.DaMarket, null),
        [Catalog.BayLeaves.Id] = new(Catalog.BayLeaves.Id, 20, 20, "20 leaves", PriceSource.DtiSrp, null),
        [Catalog.Kangkong.Id] = new(Catalog.Kangkong.Id, 45, 1000, "1 kg", PriceSource.Household, null, "Ben"),
        [Catalog.SoySauce.Id] = new(Catalog.SoySauce.Id, 21.25m, 350, "350 ml bottle", PriceSource.DtiSrp, null),
    };

    private static readonly RecipeDetail Adobo = Catalog.Recipe("Chicken adobo", 4, (Catalog.Chicken, 300), (Catalog.Garlic, 30), (Catalog.SoySauce, 120), (Catalog.BayLeaves, 3));
    private static readonly RecipeDetail Tinola = Catalog.Recipe("Chicken tinola", 4, (Catalog.Chicken, 200), (Catalog.Garlic, 15), (Catalog.Kangkong, 250));

    [Fact]
    public void Same_ingredient_is_merged_across_dishes()
    {
        var list = GroceryMath.Build([new(Adobo, 4), new(Tinola, 4)], Catalog.Fridge(), Prices);

        var chicken = list.Lines.Single(l => l.Ingredient == Catalog.Chicken);
        Assert.Equal(500, chicken.Quantity);          // 300 g + 200 g
        Assert.Equal(100, chicken.Price);             // 0.5 kg × ₱200
        Assert.Equal("Chicken adobo", chicken.FirstDish);
        Assert.Equal(["Chicken tinola"], chicken.AlsoFor);
        Assert.Equal(50, list.Lines.Single(l => l.Ingredient == Catalog.Garlic).Quantity);   // 45 g, rounded up to 50 g
    }

    [Fact]
    public void Merged_amounts_are_scaled_by_people()
    {
        var list = GroceryMath.Build([new(Adobo, 6), new(Tinola, 6)], Catalog.Fridge(), Prices);   // × 1.5
        Assert.Equal(750, list.Lines.Single(l => l.Ingredient == Catalog.Chicken).Quantity);
    }

    [Fact]
    public void The_fridge_is_subtracted_and_staples_are_skipped()
    {
        var fridge = Catalog.Fridge((Catalog.Chicken, 400), (Catalog.Garlic, 100));
        var list = GroceryMath.Build([new(Adobo, 4), new(Tinola, 4)], fridge, Prices);

        Assert.Equal(100, list.Lines.Single(l => l.Ingredient == Catalog.Chicken).Quantity);   // 500 − 400
        Assert.DoesNotContain(list.Lines, l => l.Ingredient == Catalog.Garlic);                 // 45 needed, 100 at home
        Assert.DoesNotContain(list.Lines, l => l.Ingredient == Catalog.SoySauce);               // staple
        Assert.Equal(1, list.SkippedInFridge);
    }

    [Fact]
    public void Packs_and_household_prices_are_used()
    {
        var list = GroceryMath.Build([new(Adobo, 4), new(Tinola, 4)], Catalog.Fridge(), Prices);

        var bay = list.Lines.Single(l => l.Ingredient == Catalog.BayLeaves);
        Assert.Equal((20m, 20m, PriceSource.DtiSrp), (bay.Quantity, bay.Price, bay.Source));   // one pack of 20
        var kangkong = list.Lines.Single(l => l.Ingredient == Catalog.Kangkong);
        Assert.Equal((12m, PriceSource.Household), (kangkong.Price, kangkong.Source));         // 0.25 kg × ₱45 = 11.25 → ₱12
    }

    [Fact]
    public void Lines_are_grouped_under_the_first_dish_with_subtotals()
    {
        var list = GroceryMath.Build([new(Adobo, 4), new(Tinola, 4)], Catalog.Fridge(), Prices);

        Assert.Equal(["Chicken adobo", "Chicken tinola"], list.Groups.Select(g => g.Dish));
        Assert.Equal(["Kangkong"], list.Groups[1].Lines.Select(l => l.Ingredient.Name));
        Assert.Equal(list.Total, list.Groups.Sum(g => g.Subtotal));
        Assert.Equal(100 + 7 + 20 + 12, list.Total);   // chicken, garlic (50 g → ₱7), bay leaves, kangkong
    }

    [Fact]
    public void Unmatched_and_unknown_amounts_are_handled()
    {
        var recipe = Catalog.Recipe("Herb chicken", 4, (Catalog.Chicken, 100)) with
        {
            Lines = [new RecipeLine(Catalog.Chicken, "Chicken", 100), new RecipeLine(Catalog.Ginger, "Ginger", null), new RecipeLine(null, "Basil", null)],
        };

        var list = GroceryMath.Build([new(recipe, 4)], Catalog.Fridge(), Prices);

        Assert.Equal(["Basil"], list.Unpriced);
        var ginger = list.Lines.Single(l => l.Ingredient == Catalog.Ginger);
        Assert.True(ginger.AmountEstimated);
        Assert.Equal((100m, 0m, PriceSource.None), (ginger.Quantity, ginger.Price, ginger.Source));   // 100 g guess, no price

        var haveGinger = GroceryMath.Build([new(recipe, 4)], Catalog.Fridge((Catalog.Ginger, 5)), Prices);
        Assert.DoesNotContain(haveGinger.Lines, l => l.Ingredient == Catalog.Ginger);   // some at home is enough
    }

    [Fact]
    public void Estimates_count_what_one_dish_needs()
    {
        var e = GroceryMath.Estimate(Adobo, 4, Catalog.Fridge((Catalog.Chicken, 1000)), Prices);
        Assert.Equal(2, e.ToBuy);             // garlic and bay leaves
        Assert.Equal(5 + 20, e.Cost);         // 30 g garlic ₱4.20 → ₱5, one pack of bay leaves

        var nothing = GroceryMath.Estimate(Adobo, 4, Catalog.Fridge((Catalog.Chicken, 1000), (Catalog.Garlic, 50), (Catalog.BayLeaves, 5)), Prices);
        Assert.Equal((0, 0m), (nothing.ToBuy, nothing.Cost));
    }
}

public class PriceCombineTests
{
    private static readonly DefaultPrice Pork = new() { IngredientId = 16, PricePhp = 368.86m, PerQuantity = 1000, PerLabel = "1 kg", Source = "DA_MARKET" };
    private static readonly DefaultPrice Mix = new() { IngredientId = 20, PricePhp = 25, PerQuantity = 22, PerLabel = "1 pack", Source = "DTI_SRP" };

    [Fact]
    public void Household_prices_win_and_say_who_set_them()
    {
        var ben = Guid.NewGuid();
        var own = new HouseholdPrice { IngredientId = 16, PricePhp = 420, PerQuantity = 1000, UpdatedBy = ben };

        var prices = PriceService.Combine([Pork, Mix], [own], new Dictionary<Guid, string> { [ben] = "Ben Santos" });

        Assert.Equal((420m, PriceSource.Household, "1 kg", "Ben"), (prices[16].PricePhp, prices[16].Source, prices[16].PerLabel, prices[16].SetBy));
        Assert.Equal(368.86m, prices[16].Default!.PricePhp);   // the default is kept for "Reset"
        Assert.Equal(PriceSource.DtiSrp, prices[20].Source);
    }
}

public class PriceUnitTests
{
    private static readonly Ingredient Garlic = new()
    {
        Id = 33, Name = "Garlic", BaseUnit = "g", DisplayUnit = "head", GramsPerDisplayUnit = 40,
        Units = [new("kg", 1000), new("head", 40), new("clove", 5)],
    };
    private static readonly DefaultPrice GarlicDa = new() { IngredientId = 33, PricePhp = 140, PerQuantity = 1000, PerLabel = "1 kg", Source = "DA_MARKET" };
    private static readonly DefaultPrice MixDti = new() { IngredientId = 20, PricePhp = 25, PerQuantity = 22, PerLabel = "22 g pack", Source = "DTI_SRP" };

    [Fact]
    public void Choices_start_with_the_default_then_market_amounts_then_counting_units()
    {
        var labels = PriceUnits.For(Garlic, GarlicDa).Select(u => u.Label);
        Assert.Equal(["1 kg", "500 g", "250 g", "1 clove (5 g)", "1 head (40 g)"], labels);   // "1 kg" once, no "1 kg" from the units list
    }

    [Fact]
    public void Spoons_and_cups_are_not_offered()
    {
        var oil = new Ingredient { BaseUnit = "ml", Units = [new("L", 1000), new("tbsp", 15), new("cup", 240)] };
        Assert.Equal(["1 L", "500 ml"], PriceUnits.For(oil, null).Select(u => u.Label));
        Assert.Equal(["1 pc"], PriceUnits.For(new Ingredient { BaseUnit = "pc", Units = [] }, null).Select(u => u.Label));
    }

    [Theory]
    [InlineData(1000, "1 kg")]
    [InlineData(40, "1 head (40 g)")]
    [InlineData(250, "250 g")]
    [InlineData(300, "300 g")]     // not one of the choices
    public void Labels(decimal perQuantity, string expected) => Assert.Equal(expected, PriceUnits.LabelFor(perQuantity, Garlic, GarlicDa));

    [Fact]
    public void A_household_price_per_head_is_labelled_and_bought_by_the_head()
    {
        var own = new HouseholdPrice { IngredientId = 33, PricePhp = 25, PerQuantity = 40 };
        var price = PriceService.Combine([GarlicDa], [own], new Dictionary<Guid, string>(), new Dictionary<long, Ingredient> { [33] = Garlic })[33];

        Assert.Equal("1 head (40 g)", price.PerLabel);
        Assert.False(GroceryMath.IsSoldLoose(price));
        Assert.Equal((120m, 75m), GroceryMath.PriceFor(100, price));      // 100 g needed: 3 whole heads at ₱25
    }

    [Fact]
    public void A_household_price_per_kg_on_a_packed_item_is_bought_by_weight()
    {
        var own = new HouseholdPrice { IngredientId = 20, PricePhp = 900, PerQuantity = 1000 };
        var mix = new Ingredient { Id = 20, Name = "Sinigang mix", BaseUnit = "g", DisplayUnit = "pack", GramsPerDisplayUnit = 22, Units = [new("kg", 1000), new("pack", 22)] };
        var price = PriceService.Combine([MixDti], [own], new Dictionary<Guid, string>(), new Dictionary<long, Ingredient> { [20] = mix })[20];

        Assert.Equal("1 kg", price.PerLabel);
        Assert.True(GroceryMath.IsSoldLoose(price));
        Assert.Equal((44m, 40m), GroceryMath.PriceFor(44, price));        // ₱39.60 rounded up to the peso
    }
}

public class GroceryQueryTests
{
    [Fact]
    public void Plan_choices_round_trip_through_the_address_bar()
    {
        var query = GroceryQuery.Build(1500, 4, ["lunch", "dinner"], [new RecipeKey(RecipeSource.Own, 2), new RecipeKey(RecipeSource.Spoonacular, 715538)], [12, 34]);
        Assert.Equal("budget=1500&people=4&meals=lunch,dinner&dishes=own-2,sp-715538&out=12,34", query);

        Assert.Equal([new RecipeKey(RecipeSource.Own, 2), new RecipeKey(RecipeSource.Spoonacular, 715538)], GroceryQuery.ParseKeys("own-2,sp-715538,bad,own-2"));
        Assert.Equal(["lunch", "dinner"], GroceryQuery.ParseMeals("lunch,dinner,brunch"));
        Assert.Equal(new HashSet<long> { 12, 34 }, GroceryQuery.ParseIds("12,34,x,-1"));
    }
}

public class InlinePriceTests
{
    private static readonly Dictionary<long, EffectivePrice> Prices = new()
    {
        [Catalog.Chicken.Id] = new(Catalog.Chicken.Id, 200, 1000, "1 kg", PriceSource.DaMarket, null),
        [Catalog.Garlic.Id] = new(Catalog.Garlic.Id, 140, 1000, "1 kg", PriceSource.DaMarket, null),
        [Catalog.BayLeaves.Id] = new(Catalog.BayLeaves.Id, 20, 20, "20 leaves", PriceSource.DtiSrp, null),
        [Catalog.SoySauce.Id] = new(Catalog.SoySauce.Id, 21.25m, 350, "350 ml bottle", PriceSource.DtiSrp, null),
    };

    private static readonly RecipeDetail Adobo = Catalog.Recipe("Chicken adobo", 4, (Catalog.Chicken, 300), (Catalog.Garlic, 30), (Catalog.SoySauce, 120), (Catalog.BayLeaves, 3));

    [Theory]
    [InlineData("45", 45)]
    [InlineData("₱1,250.505", 1250.51)]
    [InlineData(" 12.5 ", 12.5)]
    public void Typed_prices_are_read_to_the_centavo(string text, decimal expected) => Assert.Equal(expected, PriceUnits.ParsePrice(text));

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("abc")]
    [InlineData("1000001")]
    public void Bad_prices_are_refused(string text) => Assert.Null(PriceUnits.ParsePrice(text));

    [Fact]
    public void Editor_starts_on_the_households_amount_then_the_defaults_then_a_base_amount()
    {
        var garlicDefault = new DefaultPrice { IngredientId = Catalog.Garlic.Id, PricePhp = 140, PerQuantity = 1000, PerLabel = "1 kg", Source = "DA_MARKET" };
        Assert.Equal(40, PriceUnits.StartingPer(Catalog.Garlic, new(Catalog.Garlic.Id, 25, 40, "1 head (40 g)", PriceSource.Household, garlicDefault)));
        Assert.Equal(1000, PriceUnits.StartingPer(Catalog.Garlic, new(Catalog.Garlic.Id, 140, 1000, "1 kg", PriceSource.DaMarket, garlicDefault)));
        Assert.Equal(1000, PriceUnits.StartingPer(Catalog.Garlic, null));
        Assert.Equal(1, PriceUnits.StartingPer(new Ingredient { BaseUnit = "pc" }, null));
    }

    [Fact]
    public void Repricing_a_line_changes_only_that_line_and_the_total()
    {
        var list = GroceryMath.Build([new(Adobo, 4)], Catalog.Fridge(), Prices);
        var before = list.Total;
        var chicken = list.Lines.Single(l => l.Ingredient == Catalog.Chicken);
        Assert.Equal(60, chicken.Price);   // 300 g at ₱200/kg

        var cheaper = new EffectivePrice(Catalog.Chicken.Id, 180, 1000, "1 kg", PriceSource.Household, null, "Ana");
        var after = GroceryMath.Reprice(list, Catalog.Chicken.Id, cheaper);

        var line = after.Lines.Single(l => l.Ingredient == Catalog.Chicken);
        Assert.Equal((300m, 54m, PriceSource.Household), (line.Quantity, line.Price, line.Source));
        Assert.Equal(before - 6, after.Total);
        Assert.Equal(list.Lines.Select(l => l.Ingredient.Id), after.Lines.Select(l => l.Ingredient.Id));   // nothing moves
        Assert.Equal(list.Lines.Where(l => l.Ingredient != Catalog.Chicken), after.Lines.Where(l => l.Ingredient != Catalog.Chicken));
    }

    [Fact]
    public void Repricing_a_pack_uses_the_amount_needed_not_the_rounded_up_packs()
    {
        var list = GroceryMath.Build([new(Adobo, 4)], Catalog.Fridge(), Prices);
        var bay = list.Lines.Single(l => l.Ingredient == Catalog.BayLeaves);
        Assert.Equal(20, bay.Quantity);   // one pack of 20 leaves for the 3 needed

        // Bought loose by the piece now: pay for the 3 leaves needed, not the pack of 20.
        var after = GroceryMath.Reprice(list, Catalog.BayLeaves.Id, new EffectivePrice(Catalog.BayLeaves.Id, 2, 1, "1 pc", PriceSource.Household, null));
        var line = after.Lines.Single(l => l.Ingredient == Catalog.BayLeaves);
        Assert.Equal((3m, 6m), (line.Quantity, line.Price));
    }

    [Fact]
    public void Repricing_a_ticket_item_rounds_to_the_new_packs()
    {
        var item = new GroceryTicketItem { IngredientId = Catalog.Garlic.Id, QuantityNeeded = 50, PricePhp = 7, PriceSource = "DA_MARKET" };
        var perHead = new EffectivePrice(Catalog.Garlic.Id, 25, 40, "1 head (40 g)", PriceSource.Household, null);
        Assert.Equal((80m, 50m), GroceryMath.Reprice(item, perHead));   // 2 whole heads
        Assert.Equal((50m, 8m), GroceryMath.Reprice(item, perHead with { PricePhp = 150, PerQuantity = 1000, PerLabel = "1 kg" }));
    }
}
