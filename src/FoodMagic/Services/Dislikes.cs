using FoodMagic.Models;

namespace FoodMagic.Services;

/// <summary>Whose dislikes Cook and Grocery leave out.</summary>
public enum CookingFor
{
    /// <summary>Everyone's dislikes combined (the default).</summary>
    Household,
    /// <summary>Only the signed-in user's dislikes.</summary>
    JustMe,
}

/// <summary>One member and what they dislike, for the "Household dislikes" card.</summary>
public sealed record MemberDislikes(Member Member, IReadOnlyList<Ingredient> Dislikes);

/// <summary>Every member's dislikes, plus all of them combined (each ingredient once).</summary>
public sealed record HouseholdDislikes(IReadOnlyList<MemberDislikes> Members, IReadOnlyList<Ingredient> Combined)
{
    public static readonly HouseholdDislikes Empty = new([], []);

    /// <summary>The signed-in user's own dislikes.</summary>
    public IReadOnlyList<Ingredient> Mine => Members.FirstOrDefault(m => m.Member.IsYou)?.Dislikes ?? [];

    /// <summary>What Cook and Grocery start with as "Leave out".</summary>
    public IReadOnlyList<Ingredient> For(CookingFor who) => who == CookingFor.JustMe ? Mine : Combined;

    /// <summary>Names of the members who dislike an ingredient: "Ben, Ana".</summary>
    public IReadOnlyList<string> WhoDislikes(long ingredientId) =>
        Members.Where(m => m.Dislikes.Any(d => d.Id == ingredientId)).Select(m => m.Member.Name).ToList();
}

/// <summary>Builds the household dislikes from the database rows. Pure, so it is unit tested.</summary>
public static class DislikeView
{
    /// <param name="members">The household's members (the signed-in user is marked IsYou).</param>
    /// <param name="rows">Dislike rows Row Level Security let us read: your own, plus other members' once 015 is run.</param>
    /// <param name="ingredients">The disliked ingredients.</param>
    public static HouseholdDislikes Build(IReadOnlyList<Member> members, IEnumerable<UserDislike> rows, IEnumerable<Ingredient> ingredients)
    {
        var byId = ingredients.GroupBy(i => i.Id).ToDictionary(g => g.Key, g => g.First());
        var byUser = rows.Where(r => byId.ContainsKey(r.IngredientId))
            .GroupBy(r => r.UserId)
            .ToDictionary(g => g.Key, g => g.Select(r => byId[r.IngredientId]).DistinctBy(i => i.Id)
                .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList());

        // You first, then everyone else in the order they joined.
        var list = members
            .OrderByDescending(m => m.IsYou)
            .Select(m => new MemberDislikes(m, byUser.GetValueOrDefault(m.Id) ?? []))
            .ToList();
        var combined = list.SelectMany(m => m.Dislikes).DistinctBy(i => i.Id)
            .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
        return new HouseholdDislikes(list, combined);
    }

    /// <summary>"cooking for" in the address bar: "me" means Just me; anything else is the whole household.</summary>
    public static CookingFor Parse(string? value) =>
        string.Equals(value, "me", StringComparison.OrdinalIgnoreCase) ? CookingFor.JustMe : CookingFor.Household;

    public static string? ToQuery(CookingFor who) => who == CookingFor.JustMe ? "me" : null;
}
