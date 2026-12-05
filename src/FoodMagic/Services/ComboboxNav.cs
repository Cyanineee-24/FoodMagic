namespace FoodMagic.Services;

/// <summary>Moving the highlighted option of a search list with the arrow keys. Pure, so it is unit tested.</summary>
public static class ComboboxNav
{
    /// <summary>
    /// The next highlighted index. -1 means nothing is highlighted. Down from nothing goes to the first option,
    /// up from nothing to the last; past either end it wraps around.
    /// </summary>
    public static int Move(int active, int count, int step)
    {
        if (count <= 0) return -1;
        if (active < 0 || active >= count) return step > 0 ? 0 : count - 1;
        return ((active + step) % count + count) % count;
    }
}
