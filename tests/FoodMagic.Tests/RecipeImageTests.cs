using System.Text.RegularExpressions;
using FoodMagic.Services;

namespace FoodMagic.Tests;

public class RecipeImageTests
{
    [Theory]
    [InlineData("/images/recipes/chicken-adobo.jpg", null, "images/recipes/chicken-adobo.jpg")]
    [InlineData("https://x.supabase.co/storage/v1/object/public/recipe-images/h/a.jpg", null, "https://x.supabase.co/storage/v1/object/public/recipe-images/h/a.jpg")]
    [InlineData(null, "https://old/photo.jpg", "https://old/photo.jpg")]               // older photo_path upload
    [InlineData("javascript:alert(1)", null, null)]                                     // never used as a URL
    [InlineData("http://insecure/a.jpg", null, null)]
    [InlineData("", null, null)]
    public void Picks_a_safe_photo_url(string? imageUrl, string? legacy, string? expected) =>
        Assert.Equal(expected, RecipeImages.UrlFor(imageUrl, legacy));

    [Theory]
    [InlineData("image/jpeg", "jpg")]
    [InlineData("image/png", "png")]
    [InlineData("image/webp", null)]
    [InlineData("image/gif", null)]
    [InlineData(null, null)]
    public void Only_jpg_and_png_uploads(string? type, string? expected) =>
        Assert.Equal(expected, RecipeImages.Extension(type));

    [Theory]
    [InlineData("Chicken adobo", "chicken-adobo")]
    [InlineData("Sago't gulaman", "sagot-gulaman")]
    [InlineData("Kare-kare", "kare-kare")]
    [InlineData("  Ginataang kalabasa at sitaw ", "ginataang-kalabasa-at-sitaw")]
    [InlineData("Piñakbet", "pinakbet")]
    public void Slugs(string name, string expected) => Assert.Equal(expected, RecipeImages.Slug(name));

    private static readonly Guid Home = Guid.Parse("ee66fab3-4cee-4216-95a9-e787fd1eb5d7");
    private const string Base = "https://abc.supabase.co";

    [Fact]
    public void Deleting_finds_the_uploaded_photo_in_the_households_folder()
    {
        var files = RecipeImages.StoredFiles($"{Base}/storage/v1/object/public/recipe-images/{Home}/5f0c.jpg", null, Base + "/", Home);
        Assert.Equal([("recipe-images", $"{Home}/5f0c.jpg")], files);
    }

    [Fact]
    public void Deleting_also_finds_an_older_recipe_photos_upload()
    {
        var files = RecipeImages.StoredFiles(null, $"{Home}/old.png", Base, Home);
        Assert.Equal([("recipe-photos", $"{Home}/old.png")], files);
    }

    [Theory]
    [InlineData("/images/recipes/chicken-adobo.jpg", null)]                                                  // built-in file: never deleted
    [InlineData("https://img.spoonacular.com/recipes/1-556x370.jpg", null)]                                  // someone else's site
    [InlineData(Base + "/storage/v1/object/public/recipe-images/11111111-1111-1111-1111-111111111111/a.jpg", null)] // another household
    [InlineData(Base + "/storage/v1/object/public/recipe-images/ee66fab3-4cee-4216-95a9-e787fd1eb5d7/../x/a.jpg", null)]
    [InlineData(null, "11111111-1111-1111-1111-111111111111/a.jpg")]
    public void Deleting_never_touches_other_files(string? imageUrl, string? photoPath) =>
        Assert.Empty(RecipeImages.StoredFiles(imageUrl, photoPath, Base, Home));

    [Fact]
    public void Migration_slugs_match_the_slug_rule()
    {
        var sql = File.ReadAllText(Path.Combine(RepoRoot(), "supabase", "migrations", "011_recipe_images.sql"));
        var pairs = Regex.Matches(sql, @"^\s*\('((?:[^']|'')+)',\s*'([a-z0-9-]+)'\)", RegexOptions.Multiline);
        Assert.Equal(28, pairs.Count);
        foreach (Match m in pairs)
        {
            Assert.Equal(RecipeImages.Slug(m.Groups[1].Value.Replace("''", "'")), m.Groups[2].Value);
        }
    }

    // Found from this source file's location, so it works wherever the tests are built.
    private static string RepoRoot([System.Runtime.CompilerServices.CallerFilePath] string here = "")
    {
        var dir = new DirectoryInfo(Path.GetDirectoryName(here)!);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "supabase"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("repo root");
    }
}
