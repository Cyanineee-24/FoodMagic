using System.Text.RegularExpressions;

namespace FoodMagic.Services;

/// <summary>Invite codes look like FM-7K2Q9P (6 characters). People type them in many ways; this cleans them up.</summary>
public static partial class InviteCode
{
    public const int Length = 6;
    public const string Example = "FM-7K2Q9P";
    public const string FormatError = "Invite codes look like FM-7K2Q9P. Check it with whoever sent it.";
    public const string NotFoundError = "No household uses this code. Check it with whoever sent it.";

    /// <summary>
    /// Returns the code as FM-XXXXXX, or null if it can't be one.
    /// Accepts "fm-7k2q9p", "FM 7K2Q9P", "fm7k2q9p" and "7K2Q9P".
    /// </summary>
    public static string? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var upper = input.Trim().ToUpperInvariant();

        string rest;
        var prefixed = PrefixWithSeparator().Match(upper);
        if (prefixed.Success)
        {
            // "FM-7K2Q9P", "FM 7K2Q9P": the part after the prefix is the code.
            rest = NotAlphanumeric().Replace(prefixed.Groups[1].Value, "");
        }
        else
        {
            // "FM7K2Q9P" (prefix typed without a dash) or a bare "7K2Q9P". A bare code may itself start with FM.
            var compact = NotAlphanumeric().Replace(upper, "");
            rest = compact.Length == Length + 2 && compact.StartsWith("FM") ? compact[2..] : compact;
        }

        return rest.Length == Length ? $"FM-{rest}" : null;
    }

    [GeneratedRegex("^FM[^A-Z0-9]+(.*)$")]
    private static partial Regex PrefixWithSeparator();

    [GeneratedRegex("[^A-Z0-9]")]
    private static partial Regex NotAlphanumeric();
}
