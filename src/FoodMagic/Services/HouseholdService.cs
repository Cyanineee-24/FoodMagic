using System.Text.Json;
using FoodMagic.Models;
using Supabase.Postgrest;
using static Supabase.Postgrest.Constants;

namespace FoodMagic.Services;

/// <summary>
/// Households, members and dislikes. Every call runs as the signed-in user, so Row Level Security
/// limits it to their own household even if this code had a bug.
/// </summary>
public sealed class HouseholdService(CurrentUser currentUser, SupabaseFactory factory)
{
    private Task<Me>? me;

    /// <summary>
    /// The user's profile and household. Cached for the request or circuit (the layout and the page share it);
    /// pass reload after changing them. A failed load is retried on the next call.
    /// </summary>
    public Task<Me> GetMeAsync(bool reload = false)
    {
        if (reload || me is null || me.IsFaulted || me.IsCanceled) me = LoadMeAsync();
        return me;
    }

    private async Task<Me> LoadMeAsync()
    {
        var session = await currentUser.GetSessionAsync();
        var client = await currentUser.GetClientAsync();
        var profile = await ProfileQueries.GetProfileAsync(client, session.UserId);
        Household? household = null;
        if (profile?.HouseholdId is { } householdId)
        {
            household = await client.From<Household>()
                .Filter("id", Operator.Equals, householdId.ToString())
                .Single();
        }

        return new Me(session.UserId, session.Email, profile, household);
    }

    public async Task<IReadOnlyList<Member>> GetMembersAsync()
    {
        var current = await GetMeAsync();
        if (current.Household is null) return [];

        var client = await currentUser.GetClientAsync();
        var result = await client.From<Profile>()
            .Filter("household_id", Operator.Equals, current.Household.Id.ToString())
            .Order("created_at", Ordering.Ascending)
            .Get();

        return Members.Describe(result.Models, current.UserId, current.Household.CreatedAt);
    }

    /// <summary>Looks up an invite code. Works logged in or out. Null when no household has it.</summary>
    public async Task<HouseholdPreview?> PreviewAsync(string code, bool signedIn)
    {
        var client = signedIn ? await currentUser.GetClientAsync() : factory.CreateAnonymous();
        return await ProfileQueries.PreviewAsync(client, code);
    }

    public async Task<Household> CreateAsync(string householdName)
    {
        var current = await GetMeAsync();
        var client = await currentUser.GetClientAsync();
        var household = await ProfileQueries.CreateHouseholdAsync(client, householdName.Trim(), current.DisplayName);
        me = null;
        return household;
    }

    public async Task<Household> JoinAsync(string code)
    {
        var current = await GetMeAsync();
        var client = await currentUser.GetClientAsync();
        var household = await ProfileQueries.JoinHouseholdAsync(client, code, current.DisplayName);
        me = null;
        return household;
    }

    /// <summary>Leaves the household. The household and its fridge stay for the other members.</summary>
    public async Task LeaveAsync()
    {
        var current = await GetMeAsync();
        if (current.Profile is null) return;

        var client = await currentUser.GetClientAsync();
        await client.From<Profile>()
            .Filter("id", Operator.Equals, current.UserId.ToString())
            .Set(p => p.HouseholdId!, null)
            .Update(new QueryOptions { Returning = QueryOptions.ReturnType.Minimal });
        me = null;
    }

    // ---- Dislikes ------------------------------------------------------------------------

    public async Task<IReadOnlyList<Ingredient>> GetDislikesAsync()
    {
        var client = await currentUser.GetClientAsync();
        var userId = await currentUser.GetUserIdAsync();
        var rows = await client.From<UserDislike>()
            .Filter("user_id", Operator.Equals, userId.ToString())
            .Get();

        var ids = rows.Models.Select(d => (object)d.IngredientId).ToList();
        if (ids.Count == 0) return [];

        var ingredients = await client.From<Ingredient>()
            .Filter("id", Operator.In, ids)
            .Order("name", Ordering.Ascending)
            .Get();
        return ingredients.Models;
    }

    /// <summary>
    /// Every member's dislikes and all of them combined. Other members' rows are readable (not editable)
    /// once migration 015 is run; before that, only your own show.
    /// </summary>
    public async Task<HouseholdDislikes> GetHouseholdDislikesAsync()
    {
        var members = await GetMembersAsync();
        if (members.Count == 0) return HouseholdDislikes.Empty;

        var client = await currentUser.GetClientAsync();
        var rows = await client.From<UserDislike>()
            .Filter("user_id", Operator.In, members.Select(m => (object)m.Id.ToString()).ToList())
            .Get();

        var ids = rows.Models.Select(d => (object)d.IngredientId).Distinct().ToList();
        var ingredients = ids.Count == 0
            ? []
            : (await client.From<Ingredient>().Filter("id", Operator.In, ids).Get()).Models;
        return DislikeView.Build(members, rows.Models, ingredients);
    }

    public async Task AddDislikeAsync(long ingredientId)
    {
        var client = await currentUser.GetClientAsync();
        var userId = await currentUser.GetUserIdAsync();
        await client.From<UserDislike>().Upsert(
            new UserDislike { UserId = userId, IngredientId = ingredientId },
            new QueryOptions { Returning = QueryOptions.ReturnType.Minimal });
    }

    public async Task RemoveDislikeAsync(long ingredientId)
    {
        var client = await currentUser.GetClientAsync();
        var userId = await currentUser.GetUserIdAsync();
        await client.From<UserDislike>()
            .Filter("user_id", Operator.Equals, userId.ToString())
            .Filter("ingredient_id", Operator.Equals, ingredientId.ToString())
            .Delete();
    }

    /// <summary>Searches the shared ingredient list by name.</summary>
    public async Task<IReadOnlyList<Ingredient>> SearchIngredientsAsync(string term, int limit = 8)
    {
        var clean = SearchTerm.Clean(term);
        if (clean.Length == 0) return [];

        var client = await currentUser.GetClientAsync();
        var result = await client.From<Ingredient>()
            .Filter("name", Operator.ILike, $"%{clean}%")
            .Order("name", Ordering.Ascending)
            .Limit(limit)
            .Get();
        return result.Models;
    }
}

/// <summary>Queries shared by HouseholdService (signed-in pages) and AuthService (right after log in).</summary>
public static class ProfileQueries
{
    public static async Task<Profile?> GetProfileAsync(Supabase.Client client, Guid userId)
    {
        var result = await client.From<Profile>()
            .Filter("id", Operator.Equals, userId.ToString())
            .Get();
        return result.Models.FirstOrDefault();
    }

    public static async Task<HouseholdPreview?> PreviewAsync(Supabase.Client client, string code)
    {
        var normalized = InviteCode.Normalize(code);
        if (normalized is null) return null;

        var response = await client.Rpc("preview_household", new Dictionary<string, object> { ["p_code"] = normalized });
        return RpcJson.ParsePreview(response.Content);
    }

    public static async Task<Household> CreateHouseholdAsync(Supabase.Client client, string householdName, string userName)
    {
        var response = await client.Rpc("create_household", new Dictionary<string, object>
        {
            ["p_name"] = householdName,
            ["p_user_name"] = userName,
        });
        return RpcJson.ParseHousehold(response.Content);
    }

    public static async Task<Household> JoinHouseholdAsync(Supabase.Client client, string code, string userName)
    {
        var normalized = InviteCode.Normalize(code) ?? throw new ArgumentException(InviteCode.FormatError);
        var response = await client.Rpc("join_household", new Dictionary<string, object>
        {
            ["p_code"] = normalized,
            ["p_user_name"] = userName,
        });
        return RpcJson.ParseHousehold(response.Content);
    }
}

/// <summary>Parses what our SQL functions return.</summary>
public static class RpcJson
{
    public static HouseholdPreview? ParsePreview(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        using var doc = JsonDocument.Parse(json);
        var row = doc.RootElement.ValueKind == JsonValueKind.Array
            ? doc.RootElement.EnumerateArray().Cast<JsonElement?>().FirstOrDefault()
            : doc.RootElement;
        if (row is not { ValueKind: JsonValueKind.Object } r) return null;

        var name = r.GetProperty("name").GetString() ?? "";
        var members = r.TryGetProperty("members", out var m) && m.TryGetInt32(out var count) ? count : 0;
        return new HouseholdPreview(name, members);
    }

    public static Household ParseHousehold(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) throw new InvalidOperationException("The household function returned nothing.");
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement[0] : doc.RootElement;
        return new Household
        {
            Id = r.GetProperty("id").GetGuid(),
            Name = r.GetProperty("name").GetString() ?? "",
            InviteCode = r.GetProperty("invite_code").GetString() ?? "",
            CreatedAt = r.TryGetProperty("created_at", out var c) ? c.GetDateTimeOffset() : DateTimeOffset.UtcNow,
        };
    }
}

public static class Members
{
    /// <summary>
    /// Orders members and labels the one who created the household: the earliest member whose
    /// profile was made within two minutes of the household itself.
    /// </summary>
    public static IReadOnlyList<Member> Describe(IEnumerable<Profile> profiles, Guid me, DateTimeOffset householdCreatedAt)
    {
        var ordered = profiles.OrderBy(p => p.CreatedAt).ToList();
        var creator = ordered.FirstOrDefault(p => (p.CreatedAt - householdCreatedAt).Duration() <= TimeSpan.FromMinutes(2));
        return ordered
            .Select(p => new Member(p.Id, p.Name, p.CreatedAt, p.Id == me, creator is not null && p.Id == creator.Id))
            .ToList();
    }
}

public static class SearchTerm
{
    /// <summary>Keeps letters, digits, spaces, hyphens and apostrophes so the text is safe in a PostgREST filter.</summary>
    public static string Clean(string? term)
    {
        if (string.IsNullOrWhiteSpace(term)) return "";
        var kept = term.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '\'').ToArray();
        return string.Join(' ', new string(kept).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
