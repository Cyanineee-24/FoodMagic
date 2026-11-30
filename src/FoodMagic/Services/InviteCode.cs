using System.Text.RegularExpressions;

namespace FoodMagic.Services;

/// <summary>Invite codes look like FM-7K2Q. People type them in many ways; this cleans them up.</summary>
public static partial class InviteCode
{
    public const string FormatError = "Invite codes look like FM-7K2Q. Check it with whoever sent it.";
    public const string NotFoundError = "No household uses this code. Check it with whoever sent it.";

    /// <summary>
    /// Returns the code as FM-XXXX, or null if it can't be one.
    /// Accepts "fm-7k2q", "FM 7K2Q", "fm7k2q" and "7K2Q".
    /// </summary>
    public static string? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var upper = input.Trim().ToUpperInvariant();

        string rest;
        var prefixed = PrefixWithSeparator().Match(upper);
        if (prefixed.Success)
        {
            // "FM-7K2Q", "FM 7K2Q": the part after the prefix is the code.
            rest = NotAlphanumeric().Replace(prefixed.Groups[1].Value, "");
        }
        else
        {
            // "FM7K2Q" (prefix typed without a dash) or a bare "7K2Q". A bare code may itself start with FM.
            var compact = NotAlphanumeric().Replace(upper, "");
            rest = compact.Length == 6 && compact.StartsWith("FM") ? compact[2..] : compact;
        }

        return rest.Length == 4 ? $"FM-{rest}" : null;
    }

    [GeneratedRegex("^FM[^A-Z0-9]+(.*)$")]
    private static partial Regex PrefixWithSeparator();

    [GeneratedRegex("[^A-Z0-9]")]
    private static partial Regex NotAlphanumeric();
}
