using FoodMagic.Services;

namespace FoodMagic.Tests;

public class MoneyTests
{
    [Theory]
    [InlineData(1240, "₱1,240")]
    [InlineData(0, "₱0")]
    [InlineData(89.5, "₱89.50")]
    [InlineData(1234567.891, "₱1,234,567.89")]
    [InlineData(-45, "-₱45")]
    public void Peso_formats_like_the_mockups(decimal amount, string expected)
    {
        Assert.Equal(expected, Money.Peso(amount));
    }
}
