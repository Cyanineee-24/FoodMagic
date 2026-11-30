namespace FoodMagic.Services;

/// <summary>Dates are shown in Philippine time (UTC+8, no daylight saving).</summary>
public static class PhTime
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(8);

    public static DateTimeOffset ToManila(DateTimeOffset value) => value.ToOffset(Offset);

    /// <summary>"Nov 12", or "Nov 12, 2025" when it isn't this year.</summary>
    public static string ShortDate(DateTimeOffset value, DateTimeOffset now)
    {
        var local = ToManila(value);
        return local.Year == ToManila(now).Year
            ? local.ToString("MMM d", System.Globalization.CultureInfo.InvariantCulture)
            : local.ToString("MMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture);
    }
}
