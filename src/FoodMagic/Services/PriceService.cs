using System.Globalization;
using FoodMagic.Models;
using static Supabase.Postgrest.Constants;

namespace FoodMagic.Services;

/// <summary>
/// Default prices (DTI SRP / DA market, seeded) and the household's own prices. The household's
/// price wins. Reads and writes run as the signed-in user, so household prices stay in the household.
/// </summary>
public sealed class PriceService(CurrentUser currentUser, HouseholdService households)
{
    /// <summary>The price to use for every ingredient that has one, keyed by ingredient id.</summary>
    public async Task<IReadOnlyDictionary<long, EffectivePrice>> GetEffectiveAsync()
    {
        var me = await households.GetMeAsync();
        var client = await currentUser.GetClientAsync();
        var defaultsTask = client.From<DefaultPrice>().Get();
        var ownTask = me.Household is null
            ? Task.FromResult(new List<HouseholdPrice>())
            : client.From<HouseholdPrice>().Filter("household_id", Operator.Equals, me.Household.Id.ToString()).Get()
                .ContinueWith(t => t.Result.Models);
        var membersTask = households.GetMembersAsync();
        await Task.WhenAll(defaultsTask, ownTask, membersTask);

        var names = membersTask.Result.ToDictionary(m => m.Id, m => m.Name);
        return Combine(defaultsTask.Result.Models, ownTask.Result, names);
    }

    /// <summary>Household price wins; it uses the default's label when the quantity matches.</summary>
    public static IReadOnlyDictionary<long, EffectivePrice> Combine(
        IEnumerable<DefaultPrice> defaults, IEnumerable<HouseholdPrice> own, IReadOnlyDictionary<Guid, string> memberNames)
    {
        var result = defaults.ToDictionary(d => d.IngredientId, d => new EffectivePrice(
            d.IngredientId, d.PricePhp, d.PerQuantity, d.PerLabel, EffectivePrice.ParseSource(d.Source), d));

        foreach (var h in own)
        {
            result.TryGetValue(h.IngredientId, out var existing);
            var label = existing is not null && existing.PerQuantity == h.PerQuantity
                ? existing.PerLabel
                : UnitService.Number(h.PerQuantity);
            var setBy = h.UpdatedBy is { } by && memberNames.TryGetValue(by, out var n)
                ? n.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()
                : null;
            result[h.IngredientId] = new EffectivePrice(h.IngredientId, h.PricePhp, h.PerQuantity, label, PriceSource.Household,
                existing?.Default, setBy);
        }
        return result;
    }

    public async Task SetAsync(long ingredientId, decimal price, decimal perQuantity)
    {
        var client = await currentUser.GetClientAsync();
        await client.Rpc("set_household_price", new Dictionary<string, object?>
        {
            ["p_ingredient_id"] = ingredientId,
            ["p_price"] = price,
            ["p_per_quantity"] = perQuantity,
        });
    }

    public async Task ResetAsync(long ingredientId)
    {
        var me = await households.GetMeAsync();
        if (me.Household is null) return;
        var client = await currentUser.GetClientAsync();
        await client.From<HouseholdPrice>()
            .Filter("household_id", Operator.Equals, me.Household.Id.ToString())
            .Filter("ingredient_id", Operator.Equals, ingredientId.ToString(CultureInfo.InvariantCulture))
            .Delete();
    }
}
