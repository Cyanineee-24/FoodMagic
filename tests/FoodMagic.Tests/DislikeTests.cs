using FoodMagic.Models;
using FoodMagic.Services;

namespace FoodMagic.Tests;

public class DislikeTests
{
    private static readonly Guid AnaId = Guid.NewGuid(), BenId = Guid.NewGuid(), LolaId = Guid.NewGuid();
    private static readonly Member Ana = new(AnaId, "Ana Reyes", DateTimeOffset.UnixEpoch, IsYou: false, IsCreator: true);
    private static readonly Member Ben = new(BenId, "Ben Reyes", DateTimeOffset.UnixEpoch.AddDays(1), IsYou: true, IsCreator: false);
    private static readonly Member Lola = new(LolaId, "Lola Reyes", DateTimeOffset.UnixEpoch.AddDays(2), IsYou: false, IsCreator: false);
    private static readonly Ingredient Okra = new() { Id = 1, Name = "Okra" }, Liver = new() { Id = 2, Name = "Pork liver" }, Ampalaya = new() { Id = 3, Name = "Ampalaya (bitter gourd)" };

    private static HouseholdDislikes Sample() => DislikeView.Build(
        [Ana, Ben, Lola],
        [
            new UserDislike { UserId = BenId, IngredientId = 2 }, new UserDislike { UserId = BenId, IngredientId = 1 },
            new UserDislike { UserId = AnaId, IngredientId = 1 }, new UserDislike { UserId = AnaId, IngredientId = 3 },
        ],
        [Okra, Liver, Ampalaya]);

    [Fact]
    public void Each_member_with_their_dislikes_you_first()
    {
        var h = Sample();
        Assert.Equal(["Ben Reyes", "Ana Reyes", "Lola Reyes"], h.Members.Select(m => m.Member.Name));
        Assert.Equal(["Okra", "Pork liver"], h.Members[0].Dislikes.Select(i => i.Name));
        Assert.Equal(["Ampalaya (bitter gourd)", "Okra"], h.Members[1].Dislikes.Select(i => i.Name));
        Assert.Empty(h.Members[2].Dislikes);   // shown as "No dislikes"
    }

    [Fact]
    public void Combined_lists_each_ingredient_once()
    {
        Assert.Equal(["Ampalaya (bitter gourd)", "Okra", "Pork liver"], Sample().Combined.Select(i => i.Name));
    }

    [Fact]
    public void Cooking_for_picks_mine_or_everyones()
    {
        var h = Sample();
        Assert.Equal(["Okra", "Pork liver"], h.For(CookingFor.JustMe).Select(i => i.Name));
        Assert.Equal(3, h.For(CookingFor.Household).Count);
        Assert.Equal(["Ana Reyes", "Ben Reyes"], h.WhoDislikes(1).OrderBy(n => n));
    }

    [Fact]
    public void Before_migration_015_only_your_own_rows_come_back()
    {
        var h = DislikeView.Build([Ana, Ben], [new UserDislike { UserId = BenId, IngredientId = 2 }], [Liver]);
        Assert.Equal(["Pork liver"], h.Combined.Select(i => i.Name));
        Assert.Empty(h.Members.Single(m => !m.Member.IsYou).Dislikes);
    }

    [Theory]
    [InlineData("me", CookingFor.JustMe)]
    [InlineData("ME", CookingFor.JustMe)]
    [InlineData(null, CookingFor.Household)]
    [InlineData("household", CookingFor.Household)]
    [InlineData("junk", CookingFor.Household)]
    public void The_address_bar_choice(string? value, CookingFor expected) => Assert.Equal(expected, DislikeView.Parse(value));

    [Fact]
    public void Empty_household()
    {
        Assert.Empty(HouseholdDislikes.Empty.Combined);
        Assert.Empty(HouseholdDislikes.Empty.Mine);
    }
}
