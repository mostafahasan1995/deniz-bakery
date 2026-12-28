using Gym.Admin.Logic;
using Gym.Cafeteria.Inventory;
using Gym.Domain;
using Gym.UI;

namespace Gym.Tests.Foundation;

/// <summary>
/// A comma typed as the decimal sign ("12,50", "2,5" kg) must never become another number: 1250 dollars or 25 kg. A comma
/// separates thousands only where thousands are.
/// </summary>
public sealed class TypedNumberTests
{
    [Theory]
    [InlineData("12,50", 12.50)]
    [InlineData("12,5", 12.5)]
    [InlineData("0,75", 0.75)]
    [InlineData("١٢,٥٠", 12.50)]
    [InlineData("1,250", 1250)]
    [InlineData("1,250.75", 1250.75)]
    [InlineData("$1,234,567.80", 1234567.80)]
    [InlineData("1٬250٫5", 1250.5)]
    public void A_typed_dollar_amount_is_what_was_meant(string text, double expected) => Assert.Equal((decimal)expected, Money.Parse(text));

    [Theory]
    [InlineData("1.250,00")]
    [InlineData("12,34,56")]
    [InlineData("1,2505")]
    [InlineData("0,125")]
    [InlineData("1,250,00")]
    public void An_unclear_dollar_amount_is_refused(string text) => Assert.Null(Money.Parse(text));

    [Fact]
    public void Pounds_have_no_decimals_so_a_decimal_comma_is_refused()
    {
        Assert.Null(Money.ParseSyp("12,50"));
        Assert.Null(Money.ParseSyp("150,0"));
        Assert.Equal(150_000m, Money.ParseSyp("150,000"));
        Assert.Equal(1_400_000m, Money.ParseSyp(" 1,400,000 "));
    }

    [Fact]
    public void Quantities_costs_and_counts_read_a_decimal_comma_too()
    {
        Assert.Equal(2.5m, GoodsForms.Quantity("2,5").Value);
        Assert.Equal(0.75m, GoodsForms.Quantity("0,750").Value);
        Assert.Equal(1_200m, GoodsForms.Quantity("1,200").Value);
        Assert.Equal(0.4255m, GoodsForms.UnitCost("0,4255", Currency.Usd).Value);
        Assert.Equal(2.5m, StockForms.ParseQuantity("2,5", fractions: true));
        Assert.Equal(-1.5m, StockForms.ParseChange("−1,5", fractions: true));
        Assert.Null(StockForms.ParseQuantity("2,5"));
        Assert.Equal(1_200m, StockForms.ParseCount("1,200"));
        Assert.Null(FormChecks.WholeNumber("12,5", 0, 1_000).Value);
        Assert.Equal(1_000, FormChecks.WholeNumber("1,000", 0, 1_000).Value);
    }
}
