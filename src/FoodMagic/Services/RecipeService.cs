using System.Globalization;
using System.Text.Json;
using FoodMagic.Models;
using static Supabase.Postgrest.Constants;

namespace FoodMagic.Services;

/// <summary>What the Cook page asks for.</summary>
public sealed record CookQuery(
    string MealType,
    int People,
    IReadOnlySet<long> LeaveOut,
    bool ShowHidden = false,
    string? Search = null);

/// <summary>What the Cook page shows.</summary>
public sealed record CookResults(
    IReadOnlyList<RecipeCheck> CookNow,
    IReadOnlyList<RecipeCheck> MissingFew,
    RecipeCheck? Closest,
    int HiddenByDislikes,
    string? SpoonacularNotice,
    IReadOnlyList<RecipeCheck>? OtherMatches = null)
{
    /// <summary>When searching by name, recipes missing 3 or more still show, in their own group.</summary>
    public IReadOnlyList<RecipeCheck> Others => OtherMatches ?? [];
}

/// <summary>A household recipe being added.</summary>
public sealed record NewRecipe(
    string Name, string? Tagline, string MealType, int Servings, int? PrepMinutes, int? CookMinutes, string Difficulty,
    IReadOnlyList<(long IngredientId, decimal Quantity)> Ingredients, IReadOnlyList<string> Method);

/// <summary>
/// Recipes from our table (built-in Filipino recipes and the household's own) and Spoonacular, together.
/// Checks them against the fridge, hides ones with disliked ingredients, and ranks them:
/// "Cook now" first, then "Missing 1 to 2 ingredients". If Spoonacular fails, our recipes still show.
/// </summary>
public sealed class RecipeService(
    CurrentUser currentUser,
    HouseholdService households,
    FridgeService fridge,
    IngredientCatalog catalog,
    SpoonacularClient spoonacular,
    RecipeCache cache,
    SupabaseFactory factory,
    ILogger<RecipeService> logger)
{
    /// <summary>Older uploads (photo_path, 007_cook.sql). New uploads go to ImageBucket.</summary>
    public const string PhotoBucket = "recipe-photos";

    /// <summary>Public bucket for photos from the Add recipe form (011_recipe_images.sql): JPG/PNG, 2 MB.</summary>
    public const string ImageBucket = "recipe-images";

    public const long MaxImageBytes = 2 * 1024 * 1024;
    public const int MaxMissing = 2;
    private const int MaxFridgeIngredientsInSearch = 12;

    public static readonly string[] MealTypes = ["breakfast", "lunch", "dinner", "snack", "dessert", "drink"];

    /// <summary>The meal type that fits the time of day in Manila, for the Cook page's default.</summary>
    public static string MealTypeFor(DateTimeOffset now) => PhTime.ToManila(now).Hour switch
    {
        < 10 => "breakfast",
        < 14 => "lunch",
        < 17 => "snack",
        _ => "dinner",
    };

    // ---- Cook page --------------------------------------------------------------------------------

    /// <param name="includeSpoonacular">False for the Dashboard, so opening it doesn't spend the daily Spoonacular allowance.</param>
    public async Task<CookResults> SearchAsync(CookQuery query, CancellationToken ct = default, bool includeSpoonacular = true)
    {
        var client = await currentUser.GetClientAsync();
        var ingredients = await catalog.GetAllAsync(client, (await households.GetMeAsync()).Household?.Id);
        var fridgeRows = await fridge.GetItemsAsync();
        var fridgeById = fridgeRows.ToDictionary(r => r.IngredientId);

        var ours = await LoadOurRecipesAsync(client, ingredients, recipeId: null);

        // Spoonacular: ask for recipes that use what's in the fridge, leaving out disliked ingredients.
        var fromSpoonacular = new List<RecipeDetail>();
        string? notice = null;
        if (!includeSpoonacular)
        {
        }
        else if (spoonacular.IsConfigured)
        {
            try
            {
                var include = fridgeRows.Where(r => !r.IsStaple && r.Quantity > 0)
                    .Take(MaxFridgeIngredientsInSearch)
                    .SelectMany(r => IngredientMatcher.NamesOf(r.Name).Skip(1).DefaultIfEmpty(r.Name.ToLowerInvariant()))
                    .ToList();
                var exclude = ingredients.Where(i => query.LeaveOut.Contains(i.Id))
                    .SelectMany(i => IngredientMatcher.NamesOf(i.Name).Skip(1).DefaultIfEmpty(i.Name.ToLowerInvariant()))
                    .ToList();
                var raw = await spoonacular.SearchAsync(new SpoonacularSearch(query.MealType, include, exclude, query.Search), ct);
                await cache.SaveAsync(raw);
                var matcher = new IngredientMatcher(ingredients);
                fromSpoonacular.AddRange(raw.Select(r => SpoonacularMapper.ToDetail(r, matcher)));
            }
            catch (SpoonacularUnavailableException e)
            {
                logger.LogWarning(e, "Spoonacular search failed; showing our recipes only");
                notice = e.QuotaReached
                    ? "Today's limit for the online recipe library was reached."
                    : "The online recipe library isn't answering.";
            }
        }
        else
        {
            notice = "The online recipe library isn't set up.";
        }

        return CookRanking.Rank(ours, fromSpoonacular, query, fridgeById, notice);
    }

    // ---- Grocery plan page ------------------------------------------------------------------------

    /// <summary>
    /// Every dish that fits the meal types (ours + a few from Spoonacular per meal type), minus those with
    /// left-out ingredients. Unlike Cook, nothing is dropped for missing ingredients: buying them is the point.
    /// </summary>
    public async Task<(List<RecipeDetail> Recipes, int Hidden, string? Notice)> GetCandidatesAsync(
        IReadOnlyCollection<string> mealTypes, IReadOnlySet<long> leaveOut, CancellationToken ct = default)
    {
        var client = await currentUser.GetClientAsync();
        var ingredients = await catalog.GetAllAsync(client, (await households.GetMeAsync()).Household?.Id);
        var ours = (await LoadOurRecipesAsync(client, ingredients, recipeId: null))
            .Where(r => r.MealTypes.Any(mealTypes.Contains)).ToList();

        var fromSpoonacular = new List<RecipeDetail>();
        string? notice = null;
        if (spoonacular.IsConfigured)
        {
            var exclude = ingredients.Where(i => leaveOut.Contains(i.Id))
                .SelectMany(i => IngredientMatcher.NamesOf(i.Name).Skip(1).DefaultIfEmpty(i.Name.ToLowerInvariant()))
                .ToList();
            var matcher = new IngredientMatcher(ingredients);
            // "lunch" and "dinner" both ask Spoonacular for main courses: ask once.
            foreach (var type in mealTypes.Select(SpoonacularMapper.TypeFor).Distinct())
            {
                try
                {
                    var meal = mealTypes.First(m => SpoonacularMapper.TypeFor(m) == type);
                    var raw = await spoonacular.SearchAsync(new SpoonacularSearch(meal, [], exclude, null, Number: 6), ct);
                    await cache.SaveAsync(raw);
                    fromSpoonacular.AddRange(raw.Select(r => SpoonacularMapper.ToDetail(r, matcher)));
                }
                catch (SpoonacularUnavailableException e)
                {
                    logger.LogWarning(e, "Spoonacular search for the plan page failed");
                    notice = e.QuotaReached
                        ? "Today's limit for the online recipe library was reached."
                        : "The online recipe library isn't answering.";
                    break;
                }
            }
        }

        var all = ours.Concat(fromSpoonacular).GroupBy(r => r.Key).Select(g => g.First()).ToList();
        var kept = all.Where(r => !r.Lines.Any(l => l.Ingredient is not null && leaveOut.Contains(l.Ingredient.Id))).ToList();
        return (kept, all.Count - kept.Count, notice);
    }

    // ---- Recipe page ------------------------------------------------------------------------------

    public async Task<RecipeDetail?> GetAsync(RecipeKey key, CancellationToken ct = default)
    {
        var client = await currentUser.GetClientAsync();
        var ingredients = await catalog.GetAllAsync(client, (await households.GetMeAsync()).Household?.Id);

        if (key.Source == RecipeSource.Own)
        {
            return (await LoadOurRecipesAsync(client, ingredients, key.Id)).FirstOrDefault();
        }

        var json = await cache.GetAsync(client, key.Id);
        if (json is null)
        {
            var fetched = await spoonacular.GetRecipeAsync(key.Id, ct);
            await cache.SaveAsync([fetched]);
            json = fetched;
        }
        return SpoonacularMapper.ToDetail(json.Value, new IngredientMatcher(ingredients));
    }

    /// <summary>The fridge as a lookup, for checking one recipe.</summary>
    /// <summary>
    /// Photo URLs for several recipes at once (ticket pages). Our recipes come from one query; Spoonacular
    /// ones only from the cache, so this never spends API quota. Recipes without a photo are left out.
    /// </summary>
    public async Task<IReadOnlyDictionary<RecipeKey, string>> GetPhotoUrlsAsync(IEnumerable<RecipeKey> keys)
    {
        var wanted = keys.Distinct().ToList();
        var result = new Dictionary<RecipeKey, string>();
        if (wanted.Count == 0) return result;

        var client = await currentUser.GetClientAsync();
        var ownIds = wanted.Where(k => k.Source == RecipeSource.Own).Select(k => (object)k.Id.ToString(CultureInfo.InvariantCulture)).ToList();
        if (ownIds.Count > 0)
        {
            var rows = await client.From<Recipe>().Filter("id", Operator.In, ownIds).Get();   // Row Level Security: built-in + ours
            foreach (var r in rows.Models)
            {
                if (RecipeImages.UrlFor(r.ImageUrl, string.IsNullOrEmpty(r.PhotoPath) ? null : PublicUrl(PhotoBucket, r.PhotoPath)) is { } url)
                {
                    result[new RecipeKey(RecipeSource.Own, r.Id)] = url;
                }
            }
        }

        foreach (var key in wanted.Where(k => k.Source == RecipeSource.Spoonacular))
        {
            if (await cache.GetAsync(client, key.Id) is { } json
                && json.TryGetProperty("image", out var image) && image.ValueKind == System.Text.Json.JsonValueKind.String
                && RecipeImages.UrlFor(image.GetString(), null) is { } url)
            {
                result[key] = url;
            }
        }
        return result;
    }

    public async Task<IReadOnlyDictionary<long, FridgeRow>> GetFridgeAsync() =>
        (await fridge.GetItemsAsync()).ToDictionary(r => r.IngredientId);

    // ---- Cooking ----------------------------------------------------------------------------------

    /// <summary>Takes the recipe's amounts out of the fridge and writes cook_log, in one database transaction.</summary>
    public async Task CookAsync(RecipeCheck check)
    {
        var (deductions, _) = RecipeMath.Deductions(check);
        var client = await currentUser.GetClientAsync();
        var key = check.Recipe.Key;
        await client.Rpc("cook_recipe", new Dictionary<string, object?>
        {
            ["p_source"] = key.Source == RecipeSource.Own ? "own" : "spoonacular",
            ["p_recipe_id"] = key.Source == RecipeSource.Own ? key.Id : null,
            ["p_spoonacular_id"] = key.Source == RecipeSource.Spoonacular ? key.Id : null,
            ["p_people"] = check.People,
            ["p_deductions"] = deductions.Select(d => new Dictionary<string, object>
            {
                ["ingredient_id"] = d.Ingredient.Id,
                ["amount"] = d.Used,
            }).ToList(),
        });
    }

    // ---- Add your own recipe ----------------------------------------------------------------------

    /// <summary>
    /// Uploads a JPG or PNG (2 MB at most) into the household's folder of the recipe-images bucket.
    /// Returns its public URL, which is saved in recipes.image_url.
    /// </summary>
    public async Task<string> UploadImageAsync(byte[] data, string contentType)
    {
        if (RecipeImages.Extension(contentType) is not { } extension) throw new ArgumentException("Only JPG and PNG photos can be uploaded.", nameof(contentType));
        if (data.Length > MaxImageBytes) throw new ArgumentException("That photo is over 2 MB.", nameof(data));

        var me = await households.GetMeAsync();
        if (me.Household is null) throw new InvalidOperationException("You need a household to add recipes.");

        var path = $"{me.Household.Id}/{Guid.NewGuid():N}.{extension}";
        var client = await currentUser.GetClientAsync();
        await client.Storage.From(ImageBucket).Upload(data, path, new Supabase.Storage.FileOptions { ContentType = contentType, Upsert = false });
        return PublicUrl(ImageBucket, path);
    }

    public async Task<RecipeKey> CreateAsync(NewRecipe recipe, string? imageUrl)
    {
        var client = await currentUser.GetClientAsync();
        var response = await client.Rpc("create_household_recipe", new Dictionary<string, object?>
        {
            ["p_recipe"] = new Dictionary<string, object?>
            {
                ["name"] = recipe.Name.Trim(),
                ["tagline"] = recipe.Tagline?.Trim(),
                ["meal_types"] = new[] { recipe.MealType },
                ["servings"] = recipe.Servings,
                ["prep_minutes"] = recipe.PrepMinutes,
                ["cook_minutes"] = recipe.CookMinutes,
                ["difficulty"] = recipe.Difficulty,
                ["method"] = recipe.Method.Select(s => s.Trim()).Where(s => s.Length > 0).ToArray(),
                ["image_url"] = imageUrl,
            },
            ["p_ingredients"] = recipe.Ingredients
                .GroupBy(i => i.IngredientId)
                .Select(g => new Dictionary<string, object> { ["ingredient_id"] = g.Key, ["quantity"] = g.Sum(x => x.Quantity) })
                .ToList(),
        });

        var id = long.Parse((response.Content ?? "").Trim().Trim('"'), CultureInfo.InvariantCulture);
        return new RecipeKey(RecipeSource.Own, id);
    }

    /// <summary>
    /// Deletes one of the household's own recipes (never a built-in or Spoonacular one), then its photo.
    /// Row Level Security also limits the delete to the household. Its ingredient lines go with it
    /// (on delete cascade). Cook history and grocery tickets keep the recipe's name, so they still read fine.
    /// Returns the deleted recipe's name.
    /// </summary>
    public async Task<string> DeleteAsync(RecipeKey key)
    {
        if (key.Source != RecipeSource.Own) throw new InvalidOperationException("Only your household's own recipes can be deleted.");

        var me = await households.GetMeAsync();
        if (me.Household is null) throw new InvalidOperationException("You need a household to delete recipes.");
        var householdId = me.Household.Id.ToString();
        var id = key.Id.ToString(CultureInfo.InvariantCulture);

        var client = await currentUser.GetClientAsync();
        var found = await client.From<Recipe>()
            .Filter("id", Operator.Equals, id)
            .Filter("household_id", Operator.Equals, householdId)
            .Get();
        var recipe = found.Models.FirstOrDefault()
            ?? throw new InvalidOperationException("That recipe isn't one of your household's, so it can't be deleted.");

        await client.From<Recipe>()
            .Filter("id", Operator.Equals, id)
            .Filter("household_id", Operator.Equals, householdId)
            .Delete();

        var gone = await client.From<Recipe>().Filter("id", Operator.Equals, id).Get();
        if (gone.Models.Count > 0) throw new InvalidOperationException("The recipe could not be deleted.");

        // The recipe is gone; now its photo. A photo that can't be removed is only logged (nothing shows it any more).
        foreach (var (bucket, path) in RecipeImages.StoredFiles(recipe.ImageUrl, recipe.PhotoPath, factory.Url, me.Household.Id))
        {
            try
            {
                var removed = await client.Storage.From(bucket).Remove([path]);
                if (removed is null || removed.Count == 0) logger.LogWarning("Recipe {Id} deleted but its photo {Bucket}/{Path} was not removed (not found or not allowed)", key.Id, bucket, path);
            }
            catch (Exception e)
            {
                logger.LogWarning(e, "Recipe {Id} deleted but its photo {Bucket}/{Path} could not be removed", key.Id, bucket, path);
            }
        }

        return recipe.Name;
    }

    private string PublicUrl(string bucket, string path) =>
        $"{factory.Url.TrimEnd('/')}/storage/v1/object/public/{bucket}/{path}";

    // ---- Loading our recipes ------------------------------------------------------------------------

    private async Task<List<RecipeDetail>> LoadOurRecipesAsync(Supabase.Client client, IReadOnlyList<Ingredient> ingredients, long? recipeId)
    {
        // Row Level Security returns built-in recipes plus this household's own.
        var recipesQuery = client.From<Recipe>();
        var linesQuery = client.From<RecipeIngredient>();
        var recipesTask = recipeId is null
            ? recipesQuery.Get()
            : recipesQuery.Filter("id", Operator.Equals, recipeId.Value.ToString(CultureInfo.InvariantCulture)).Get();
        var linesTask = recipeId is null
            ? linesQuery.Get()
            : linesQuery.Filter("recipe_id", Operator.Equals, recipeId.Value.ToString(CultureInfo.InvariantCulture)).Get();
        await Task.WhenAll(recipesTask, linesTask);

        var byId = ingredients.ToDictionary(i => i.Id);
        var linesByRecipe = linesTask.Result.Models.GroupBy(l => l.RecipeId).ToDictionary(g => g.Key, g => g.ToList());
        return recipesTask.Result.Models.Select(r => ToDetail(r, linesByRecipe.GetValueOrDefault(r.Id) ?? [], byId)).ToList();
    }

    private RecipeDetail ToDetail(Recipe r, List<RecipeIngredient> lines, Dictionary<long, Ingredient> byId) => new()
    {
        Key = new RecipeKey(RecipeSource.Own, r.Id),
        Name = r.Name,
        Tagline = r.Tagline,
        MealTypes = r.MealTypes,
        Servings = r.Servings,
        PrepMinutes = r.PrepMinutes,
        CookMinutes = r.CookMinutes,
        Difficulty = r.Difficulty,
        Method = r.Method,
        PhotoUrl = RecipeImages.UrlFor(r.ImageUrl, string.IsNullOrEmpty(r.PhotoPath) ? null : PublicUrl(PhotoBucket, r.PhotoPath)),
        IsHouseholdRecipe = r.HouseholdId is not null,
        Lines = lines.Where(l => byId.ContainsKey(l.IngredientId))
            .Select(l => new RecipeLine(byId[l.IngredientId], byId[l.IngredientId].Name, l.Quantity))
            .OrderBy(l => l.Ingredient!.IsStaple)
            .ToList(),
    };
}

/// <summary>Filtering and ranking for the Cook page. Pure, so it is unit tested.</summary>
public static class CookRanking
{
    public static CookResults Rank(
        IEnumerable<RecipeDetail> ours, IEnumerable<RecipeDetail> fromSpoonacular, CookQuery query,
        IReadOnlyDictionary<long, FridgeRow> fridge, string? spoonacularNotice)
    {
        var search = SearchTerm.Clean(query.Search).ToLowerInvariant();
        var candidates = ours
            .Where(r => r.MealTypes.Contains(query.MealType))
            .Where(r => search.Length == 0
                || r.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                || r.Lines.Any(l => l.Name.Contains(search, StringComparison.OrdinalIgnoreCase)))
            .Concat(fromSpoonacular.Where(r => r.MealTypes.Count == 0 || r.MealTypes.Contains(query.MealType)))
            .GroupBy(r => r.Key).Select(g => g.First())
            .ToList();

        var hidden = 0;
        var checks = new List<RecipeCheck>();
        foreach (var recipe in candidates)
        {
            var disliked = recipe.Lines.Any(l => l.Ingredient is not null && query.LeaveOut.Contains(l.Ingredient.Id));
            if (disliked)
            {
                hidden++;
                if (!query.ShowHidden) continue;
            }
            checks.Add(RecipeMath.Check(recipe, query.People, fridge));
        }

        static IOrderedEnumerable<RecipeCheck> Order(IEnumerable<RecipeCheck> list) => list
            .OrderBy(c => c.MissingCount)
            .ThenByDescending(c => c.UsedFromFridge)
            .ThenBy(c => c.Recipe.Source)          // ours before Spoonacular on a tie
            .ThenBy(c => c.Recipe.Name, StringComparer.OrdinalIgnoreCase);

        var cookNow = Order(checks.Where(c => c.CanCookNow)).ToList();
        var missingFew = Order(checks.Where(c => c.MissingCount is > 0 and <= RecipeService.MaxMissing)).ToList();
        var others = search.Length > 0 ? Order(checks.Where(c => c.MissingCount > RecipeService.MaxMissing)).ToList() : [];
        var closest = cookNow.Count == 0 && missingFew.Count == 0 && others.Count == 0 ? Order(checks).FirstOrDefault() : null;
        return new CookResults(cookNow, missingFew, closest, hidden, spoonacularNotice, others);
    }
}

/// <summary>Rules for recipe photos, kept here so they can be unit tested.</summary>
public static class RecipeImages
{
    /// <summary>File extension for an allowed upload type, or null if the type isn't allowed (JPG and PNG only).</summary>
    public static string? Extension(string? contentType) => contentType switch
    {
        "image/jpeg" => "jpg",
        "image/png" => "png",
        _ => null,
    };

    /// <summary>
    /// The URL to show: image_url when it is one of ours (/images/recipes/…) or https, otherwise the
    /// older photo_path upload, otherwise none (the card shows its coloured block).
    /// </summary>
    public static string? UrlFor(string? imageUrl, string? legacyUrl)
    {
        if (!string.IsNullOrWhiteSpace(imageUrl))
        {
            var url = imageUrl.Trim();
            if (url.StartsWith("/images/recipes/", StringComparison.Ordinal)) return url[1..];   // relative to the app's base href
            if (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return url;
        }
        return legacyUrl;
    }

    /// <summary>
    /// The uploaded photo files a household recipe owns, as (bucket, path): its recipe-images upload (from the
    /// public URL) and/or an older recipe-photos upload (photo_path). Only files in the household's own folder;
    /// built-in /images/recipes/… files and other sites' URLs are never touched.
    /// </summary>
    public static IReadOnlyList<(string Bucket, string Path)> StoredFiles(string? imageUrl, string? photoPath, string supabaseUrl, Guid householdId)
    {
        var files = new List<(string, string)>();
        var folder = householdId.ToString() + "/";
        var prefix = $"{supabaseUrl.TrimEnd('/')}/storage/v1/object/public/{RecipeService.ImageBucket}/";
        if (imageUrl is { } url && url.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            var path = Uri.UnescapeDataString(url[prefix.Length..].Split('?', '#')[0]);
            if (IsSafePath(path, folder)) files.Add((RecipeService.ImageBucket, path));
        }
        if (photoPath is { } old && IsSafePath(old, folder)) files.Add((RecipeService.PhotoBucket, old));
        return files;
    }

    private static bool IsSafePath(string path, string folder) =>
        path.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && path.Length > folder.Length && !path.Contains("..", StringComparison.Ordinal);

    /// <summary>"chicken-adobo" for "Chicken adobo", "sagot-gulaman" for "Sago't gulaman": the file name for a built-in recipe's photo.</summary>
    public static string Slug(string name)
    {
        var plain = new string(name.Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
            .Where(c => c is not ('\'' or '’'))
            .ToArray()).ToLowerInvariant();
        var dashed = System.Text.RegularExpressions.Regex.Replace(plain, "[^a-z0-9]+", "-");
        return dashed.Trim('-');
    }
}
