namespace Gym.Domain;

/// <summary>How an item is sold (docs/PLAN.md "Selling (Deniz)"). Stored and sent as their names.</summary>
public enum ProductOptionKind
{
    /// <summary>A box or bag with a fixed quantity of the item (half a kilo, a kilo).</summary>
    Pack = 0,

    /// <summary>One size of the item (small, medium, large; a cake for 6 people).</summary>
    Size = 1,

    /// <summary>By weight: the cashier types what the scale shows; <see cref="ProductOption.Price"/> is the price of one unit (a kilo).</summary>
    Weight = 2,

    /// <summary>Made as the customer asks: the cashier types what it is and its price.</summary>
    Custom = 3,
}

/// <summary>
/// One way of selling an item. An item without any is sold by the piece at its own price. Never deleted: one that is not wanted
/// any more is switched off, because old receipts name it.
/// </summary>
public class ProductOption
{
    public const int NameMaxLength = 100;

    public int Id { get; set; }

    public int ProductId { get; set; }

    public Product? Product { get; set; }

    public string NameEn { get; set; } = "";

    public string NameAr { get; set; } = "";

    public ProductOptionKind Kind { get; set; }

    /// <summary>What one count takes from the stock, in the item's unit (a half-kilo box of an item in kilograms: 0.5). By weight: 1.</summary>
    public decimal Quantity { get; set; } = 1;

    /// <summary>The price of one count (by weight: of one unit), in the item's <see cref="Product.PriceCurrency"/>. 0: not set yet.</summary>
    public decimal Price { get; set; }

    /// <summary>For a trader; null: the retail price.</summary>
    public decimal? WholesalePrice { get; set; }

    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;
}

/// <summary>What one count of a sale line is: its goods, its text and its price.</summary>
/// <param name="PackQuantity">The goods of one count, in the item's unit.</param>
/// <param name="OptionName">What was sold, as text (null: the item itself, by the piece).</param>
/// <param name="UnitPrice">The price of one count.</param>
/// <param name="IsChanged">The price was typed instead of the item's own.</param>
public sealed record SoldAs(decimal PackQuantity, string? OptionName, decimal UnitPrice, bool IsChanged = false);

/// <summary>The rules of a sale line, the same on the server, on a till without the server and in the cart.</summary>
public static class SellingRules
{
    public const int OptionTextMaxLength = 200;

    /// <summary>
    /// The price of a weight: price × weight, rounded to what can be paid: the nearest multiple of the pounds rounding step (a
    /// half goes up), or cents.
    /// </summary>
    public static decimal WeightPrice(decimal unitPrice, decimal weight, Currency currency, int sypRoundingStep) =>
        currency == Currency.Syp ? CurrencyRules.ToSyp(weight, unitPrice, sypRoundingStep) : CurrencyRules.RoundUsd(unitPrice * weight);

    /// <summary>The wholesale price for a trader when the item has one, else the retail price.</summary>
    public static decimal PriceFor(bool trader, decimal price, decimal? wholesale) => trader ? wholesale ?? price : price;

    /// <summary>
    /// What one count of a line is. <paramref name="option"/> null: the item by the piece. A weight needs
    /// <paramref name="weight"/> (<c>weight_required</c>), a custom one its <paramref name="typedPrice"/> (<c>price_required</c>).
    /// A typed price on the other ways replaces the item's own (<see cref="SoldAs.IsChanged"/>).
    /// </summary>
    public static SoldAs Of(
        decimal productPrice, decimal? productWholesale, ProductUnit unit, Currency currency, ProductOption? option, decimal? weight, string? typedText,
        decimal? typedPrice, bool trader, int sypRoundingStep)
    {
        var typed = typedPrice is { } value ? CurrencyRules.CheckAmount(value, currency, "Price") : (decimal?)null;
        var text = string.IsNullOrWhiteSpace(typedText) ? null : typedText.Trim();
        if (text is { Length: > OptionTextMaxLength })
        {
            text = text[..OptionTextMaxLength];
        }

        if (option is null)
        {
            var own = PriceFor(trader, productPrice, productWholesale);
            return new SoldAs(1, text, typed ?? own, typed is not null && typed != own);
        }

        switch (option.Kind)
        {
            case ProductOptionKind.Custom:
                return new SoldAs(QuantityRules.Trim(option.Quantity), text ?? option.NameAr, typed ?? throw new DomainException("price_required", "Type the price."));

            case ProductOptionKind.Weight:
            {
                var weighed = QuantityRules.CheckPositive(weight ?? throw new DomainException("weight_required", "Type the weight."));
                var price = WeightPrice(PriceFor(trader, option.Price, option.WholesalePrice), weighed, currency, sypRoundingStep);
                return new SoldAs(weighed, UnitNames.Quantity(weighed, unit, arabic: true), typed ?? price, typed is not null && typed != price);
            }

            default:
            {
                var price = PriceFor(trader, option.Price, option.WholesalePrice);
                return new SoldAs(QuantityRules.Trim(option.Quantity), option.NameAr, typed ?? price, typed is not null && typed != price);
            }
        }
    }

    /// <summary>
    /// The price of one unit of an item sold in several ways, for the value of its stock and its margin only (a sale never
    /// reads it): the first priced way's price ÷ its quantity, one unit's own box first.
    /// </summary>
    public static decimal? UnitPriceOf(IEnumerable<ProductOption> options, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options
            .Where(o => o is { IsActive: true, Price: > 0, Quantity: > 0 } && o.Kind != ProductOptionKind.Custom)
            .OrderByDescending(o => o.Quantity == 1).ThenBy(o => o.SortOrder)
            .Select(o => (decimal?)CurrencyRules.Round(o.Price / o.Quantity, currency))
            .FirstOrDefault();
    }

    /// <summary>
    /// The name of a sold line in one language: "Barazek · Kilo box", "Bread · 0.75 kg". <paramref name="optionName"/> is the
    /// text kept with the sale (Arabic, or as typed); English takes the way's own English name.
    /// </summary>
    public static string LineName(
        string productName, string? optionName, string? optionNameEn, ProductOptionKind? kind, decimal packQuantity, ProductUnit unit, bool arabic)
    {
        var option = arabic || optionName is null ? optionName
            : kind switch
            {
                ProductOptionKind.Weight => UnitNames.Quantity(packQuantity, unit, arabic: false),
                ProductOptionKind.Pack or ProductOptionKind.Size when packQuantity > 0 && !string.IsNullOrWhiteSpace(optionNameEn) => optionNameEn,
                _ => optionName,
            };
        return string.IsNullOrWhiteSpace(option) ? productName : productName + " · " + option;
    }
}

/// <summary>The short names of the units on receipts and in lists.</summary>
public static class UnitNames
{
    public static string Of(ProductUnit unit, bool arabic) => unit switch
    {
        ProductUnit.Kilogram => arabic ? "كغ" : "kg",
        ProductUnit.Gram => arabic ? "غ" : "g",
        ProductUnit.Litre => arabic ? "ل" : "l",
        ProductUnit.Millilitre => arabic ? "مل" : "ml",
        _ => arabic ? "قطعة" : "pcs",
    };

    /// <summary>"0.75 kg".</summary>
    public static string Quantity(decimal quantity, ProductUnit unit, bool arabic) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{QuantityRules.Trim(quantity)} {Of(unit, arabic)}");
}
