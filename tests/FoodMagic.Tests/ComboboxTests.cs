using FoodMagic.Services;

namespace FoodMagic.Tests;

public class ComboboxTests
{
    [Theory]
    [InlineData(-1, 5, 1, 0)]    // Down from nothing: first
    [InlineData(-1, 5, -1, 4)]   // Up from nothing: last
    [InlineData(0, 5, 1, 1)]
    [InlineData(4, 5, 1, 0)]     // Down past the end wraps to the first
    [InlineData(0, 5, -1, 4)]    // Up past the start wraps to the last
    [InlineData(2, 5, -1, 1)]
    [InlineData(7, 5, 1, 0)]     // highlight left over from a longer list: start again
    [InlineData(0, 0, 1, -1)]    // no options: nothing highlighted
    [InlineData(0, 1, 1, 0)]     // one option stays highlighted
    public void Arrow_keys_move_and_wrap(int active, int count, int step, int expected) =>
        Assert.Equal(expected, ComboboxNav.Move(active, count, step));
}
