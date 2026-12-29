using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Gym.Cafeteria.Receipts;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Cafeteria.Sales;

/// <summary>What happened when an item was added to the cart.</summary>
public enum AddResult
{
    Added,

    /// <summary>The item is not for sale (inactive).</summary>
    Inactive,

    /// <summary>The manager has not set its price yet (0).</summary>
    NoPrice,
}

/// <summary>How an item goes into the cart: one of its ways of selling, with what the cashier typed.</summary>
/// <param name="Weight">By weight: what the scale shows, in the item's unit.</param>
/// <param name="Text">As ordered: what it is ("10 people, blue").</param>
/// <param name="Price">As ordered: the price agreed.</param>
public sealed record SellChoice(ProductOptionDto Option, decimal? Weight = null, string? Text = null, decimal? Price = null);

/// <summary>
/// One cart line: a product, the way it is sold and how many. The price is the product's current price (the server uses the
/// same), unless a manager typed another (<see cref="TypedPrice"/>).
/// </summary>
public sealed class CartLine : ObservableObject
{
    private ProductDto product;
    private int quantity;
    private int? shortBy;
    private AppLanguage language;
    private SellChoice? choice;
    private decimal? typedPrice;
    private bool trader;
    private int roundingStep;
    private SoldAs sold;

    public CartLine(ProductDto product, int quantity, AppLanguage language = AppLanguage.English, SellChoice? choice = null, bool trader = false, int roundingStep = CurrencyRules.DefaultSypRoundingStep)
    {
        ArgumentNullException.ThrowIfNull(product);
        this.product = product;
        this.quantity = quantity;
        this.language = language;
        this.choice = choice;
        this.trader = trader;
        this.roundingStep = roundingStep;
        typedPrice = choice?.Price;
        sold = Work();
    }

    /// <summary>The way it is sold; null: by the piece.</summary>
    public SellChoice? Choice => choice;

    /// <summary>The price of one typed for this sale; null: the item's own.</summary>
    public decimal? TypedPrice
    {
        get => typedPrice;
        internal set
        {
            typedPrice = value;
            Rework();
        }
    }

    /// <summary>The price was changed by hand (not for an item made as ordered, which always has a typed price).</summary>
    public bool IsPriceChanged => sold.IsChanged;

    /// <summary>The goods of the line, in the item's unit (two half-kilo boxes: 1).</summary>
    public decimal Goods => sold.PackQuantity * Quantity;

    private decimal unrecorded;

    /// <summary>How much of the line is above the recorded stock (nothing stops: it is only marked).</summary>
    public decimal Unrecorded
    {
        get => unrecorded;
        internal set
        {
            if (SetProperty(ref unrecorded, value))
            {
                OnPropertyChanged(nameof(IsUnrecorded));
                OnPropertyChanged(nameof(UnrecordedText));
            }
        }
    }

    public bool IsUnrecorded => Unrecorded > 0;

    public string UnrecordedText => CafeteriaStationText.Unrecorded(Unrecorded, Product.Unit, Language);

    /// <summary>A trader's line shows the wholesale price.</summary>
    internal void Reprice(bool forTrader, int step)
    {
        if (trader != forTrader || roundingStep != step)
        {
            trader = forTrader;
            roundingStep = step;
            Rework();
        }
    }

    /// <summary>The item as the server has it now; its way of selling with it. A price typed in the other currency is dropped.</summary>
    internal void Refresh(ProductDto value)
    {
        if (value.PriceCurrency != product.PriceCurrency)
        {
            typedPrice = null;
        }

        if (choice is not null && value.Options?.FirstOrDefault(o => o.Id == choice.Option.Id) is { } option)
        {
            choice = choice with { Option = option };
        }

        product = value;
        Rework();
    }

    private SoldAs Work() => SellingRules.Of(
        product.Price, product.WholesalePrice, product.Unit, product.PriceCurrency, choice?.Option.ToRules(), choice?.Weight, choice?.Text,
        choice?.Option.Kind == ProductOptionKind.Custom ? typedPrice ?? 0 : typedPrice, trader, roundingStep);

    private void Rework()
    {
        sold = Work();
        OnPropertyChanged(nameof(Product));
        OnPropertyChanged(nameof(UnitPrice));
        OnPropertyChanged(nameof(LineTotal));
        OnPropertyChanged(nameof(CanIncrease));
        OnPropertyChanged(nameof(IsPriceChanged));
        RaiseTexts();
    }

    /// <summary>The language of <see cref="Name"/> and the other texts.</summary>
    public AppLanguage Language
    {
        get => language;
        internal set
        {
            if (SetProperty(ref language, value))
            {
                RaiseTexts();
            }
        }
    }

    /// <summary>"Barazek · Kilo box".</summary>
    public string Name => SellingRules.LineName(
        ReceiptLayout.ProductName(Product.NameEn, Product.NameAr, Language), sold.OptionName, choice?.Option.NameEn, choice?.Option.Kind, sold.PackQuantity, Product.Unit,
        Language == AppLanguage.Arabic);

    /// <summary>"Only 3 in stock" after the server refused the sale, else empty.</summary>
    public string ShortText => ShortBy is { } missing && missing > 0
        ? CafeteriaText.OnlyInStock.Format(Language, NumberText.Format(Math.Max(0, Quantity - missing)))
        : "";

    public string DecreaseName => (Quantity <= 1 ? CafeteriaText.RemoveItem : CafeteriaText.RemoveOne).Format(Language, Name);

    public string IncreaseName => CafeteriaText.AddOne.Format(Language, Name);

    public ProductDto Product => product;

    public int ProductId => Product.Id;

    public int Quantity
    {
        get => quantity;
        internal set
        {
            if (SetProperty(ref quantity, value))
            {
                OnPropertyChanged(nameof(LineTotal));
                OnPropertyChanged(nameof(CanIncrease));
                RaiseTexts();
            }
        }
    }

    /// <summary>The price of one count, in the product's currency.</summary>
    public decimal UnitPrice => sold.UnitPrice;

    public decimal LineTotal => UnitPrice * Quantity;

    public bool CanIncrease => Quantity < Product.SellableStock;

    /// <summary>Set after the server refused the sale: how many are missing (null = enough stock).</summary>
    public int? ShortBy
    {
        get => shortBy;
        internal set
        {
            if (SetProperty(ref shortBy, value))
            {
                OnPropertyChanged(nameof(IsShort));
                OnPropertyChanged(nameof(ShortText));
            }
        }
    }

    public bool IsShort => ShortBy is > 0;

    private void RaiseTexts()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(ShortText));
        OnPropertyChanged(nameof(UnrecordedText));
        OnPropertyChanged(nameof(DecreaseName));
        OnPropertyChanged(nameof(IncreaseName));
    }
}

/// <summary>
/// The cashier's current order. Money is US dollars with cents (decimal), so the totals are exact sums.
/// The stock never stops a sale: goods that were not entered yet bring it below zero.
/// </summary>
public sealed class Cart : ObservableObject
{
    private AppLanguage language;

    public Cart()
    {
        Lines.CollectionChanged += OnLinesChanged;
    }

    /// <summary>The language of the line texts.</summary>
    public AppLanguage Language
    {
        get => language;
        set
        {
            if (SetProperty(ref language, value))
            {
                foreach (var line in Lines)
                {
                    line.Language = value;
                }
            }
        }
    }

    public ObservableCollection<CartLine> Lines { get; } = [];

    /// <summary>Sum of the line totals, US dollars.</summary>
    public decimal Total => Lines.Sum(line => line.LineTotal);

    /// <summary>Number of pieces (2 waters + 1 bar = 3).</summary>
    public int ItemCount => Lines.Sum(l => l.Quantity);

    public bool IsEmpty => Lines.Count == 0;

    public bool HasShortage => Lines.Any(l => l.IsShort);

    /// <summary>How many of a product, in all its ways.</summary>
    public int QuantityOf(int productId) => Lines.Where(l => l.ProductId == productId).Sum(l => l.Quantity);

    /// <summary>The goods of a product in the cart, in its unit.</summary>
    public decimal GoodsOf(int productId) => Lines.Where(l => l.ProductId == productId).Sum(l => l.Goods);

    /// <summary>The first line of a product.</summary>
    public CartLine? Find(int productId) => Lines.FirstOrDefault(l => l.ProductId == productId);

    /// <summary>The line the last <see cref="Add"/> made or raised.</summary>
    public CartLine? LastAdded { get; private set; }

    /// <summary>The sale is a trader's: wholesale prices where the items have them.</summary>
    public bool IsTrader { get; private set; }

    private int roundingStep = CurrencyRules.DefaultSypRoundingStep;

    /// <summary>Whose prices the lines show, and the pounds rounding step for weights.</summary>
    public void SetPricing(bool trader, int step)
    {
        IsTrader = trader;
        roundingStep = step;
        foreach (var line in Lines)
        {
            line.Reprice(trader, step);
        }
    }

    /// <summary>Another price for one of this line in this sale (null: the item's own again).</summary>
    public static void ChangePrice(CartLine line, decimal? price)
    {
        ArgumentNullException.ThrowIfNull(line);
        line.TypedPrice = price;
    }

    /// <summary>Adds one of <paramref name="product"/> (a tile tap or a barcode scan), by the piece or as <paramref name="choice"/>.</summary>
    public AddResult Add(ProductDto product, SellChoice? choice = null)
    {
        ArgumentNullException.ThrowIfNull(product);
        if (!product.IsActive)
        {
            return AddResult.Inactive;
        }

        if ((choice is null ? product.Price : choice.Option.Kind == ProductOptionKind.Custom ? choice.Price ?? 0 : choice.Option.Price) <= 0)
        {
            return AddResult.NoPrice;
        }

        // The same thing again raises its line; another way, weight, text or price is a line of its own.
        var line = Lines.FirstOrDefault(l => l.ProductId == product.Id && l.TypedPrice == choice?.Price && l.Choice?.Option.Id == choice?.Option.Id && l.Choice?.Weight == choice?.Weight && l.Choice?.Text == choice?.Text);
        if (line is null)
        {
            line = new CartLine(product, 1, language, choice, IsTrader, roundingStep);
            Lines.Add(line);
        }
        else
        {
            line.Refresh(product);
            Increase(line);
        }

        LastAdded = line;
        return AddResult.Added;
    }

    /// <summary>The + button.</summary>
    public bool Increase(CartLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (!line.CanIncrease)
        {
            return false;
        }

        line.Quantity++;
        line.ShortBy = null;
        LastAdded = line;
        return true;
    }

    /// <summary>The − button: one less, and the line goes away at zero.</summary>
    public void Decrease(CartLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (line.Quantity <= 1)
        {
            Lines.Remove(line);
            return;
        }

        line.Quantity--;
        if (line.ShortBy is { } shortBy)
        {
            line.ShortBy = shortBy > 1 ? shortBy - 1 : null;
        }
    }

    public void Remove(CartLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        Lines.Remove(line);
    }

    public void Clear()
    {
        // Clear() raises Reset without the old items: unhook the lines first.
        foreach (var line in Lines)
        {
            line.PropertyChanged -= OnLineChanged;
        }

        Lines.Clear();
    }

    /// <summary>New price, name or stock of a product from the server (live update or reload).</summary>
    public void UpdateProduct(ProductDto product)
    {
        ArgumentNullException.ThrowIfNull(product);
        foreach (var line in Lines.Where(l => l.ProductId == product.Id).ToList())
        {
            line.Refresh(product);
            if (line is { TypedPrice: null, Choice.Option.Kind: ProductOptionKind.Custom })
            {
                Lines.Remove(line); // its price was agreed in the other currency
            }
        }
    }

    /// <summary>Marks the lines the server could not sell: <paramref name="available"/> is the stock per product.</summary>
    public void MarkShortages(IReadOnlyDictionary<int, int> available)
    {
        ArgumentNullException.ThrowIfNull(available);
        foreach (var line in Lines)
        {
            line.ShortBy = available.TryGetValue(line.ProductId, out var stock) && line.Quantity > stock ? line.Quantity - stock : null;
        }

        OnPropertyChanged(nameof(HasShortage));
    }

    /// <summary>The lines for <c>POST /api/sales</c>.</summary>
    public IReadOnlyList<SaleLineRequest> ToSaleLines() => Lines.Select(l => new SaleLineRequest(l.ProductId, l.Quantity, l.Choice?.Option.Id, l.Choice?.Weight, l.Choice?.Text, l.TypedPrice)).ToList();

    private void OnLinesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
        {
            foreach (CartLine line in e.OldItems)
            {
                line.PropertyChanged -= OnLineChanged;
            }
        }

        if (e.NewItems is not null)
        {
            foreach (CartLine line in e.NewItems)
            {
                line.PropertyChanged += OnLineChanged;
            }
        }

        Raise();
        OnPropertyChanged(nameof(IsEmpty));
    }

    private void OnLineChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CartLine.Quantity) or nameof(CartLine.Product) or nameof(CartLine.ShortBy))
        {
            Raise();
        }
    }

    /// <summary>Marks what is above the stock each item has now, line by line (the server's rule when the sale is saved).</summary>
    private void MarkUnrecorded()
    {
        foreach (var item in Lines.GroupBy(l => l.ProductId))
        {
            var left = item.First().Product.Stock;
            foreach (var line in item)
            {
                line.Unrecorded = line.Product is { TracksStock: true, HasQuantity: true } ? StockRules.Unrecorded(left, line.Goods) : 0;
                left -= line.Goods;
            }
        }
    }

    private void Raise()
    {
        MarkUnrecorded();
        OnPropertyChanged(nameof(Total));
        OnPropertyChanged(nameof(ItemCount));
        OnPropertyChanged(nameof(HasShortage));
    }
}

/// <summary>
/// Cash helpers for the charge panel. Amounts are in the currency the customer pays in: US dollars (cents) or
/// whole Syrian pounds.
/// </summary>
public static class CashMath
{
    /// <summary>The change to give back, or null when no amount was typed or it is less than the amount due.</summary>
    public static decimal? ChangeDue(decimal due, decimal? cashReceived) =>
        cashReceived is { } cash && cash >= due ? cash - due : null;

    /// <summary>
    /// Quick amounts for the "cash received" buttons, distinct and ascending, at most 4. Pounds: the exact amount,
    /// then rounded up to the next 5,000, 10,000 and 50,000 (the notes customers usually hand over). Dollars: the
    /// exact amount, then the next $1, $5, $10 and $20.
    /// </summary>
    public static IReadOnlyList<decimal> QuickAmounts(decimal due, Currency currency = Currency.Usd)
    {
        if (due <= 0)
        {
            return [];
        }

        var steps = currency == Currency.Syp ? new[] { 5_000m, 10_000m, 50_000m } : new[] { 1m, 5m, 10m, 20m };
        return new[] { due }.Concat(steps.Select(step => RoundUp(due, step)))
            .Distinct()
            .Order()
            .Take(4)
            .ToList();
    }

    /// <summary>The smallest multiple of <paramref name="step"/> that is at least <paramref name="amount"/>.</summary>
    public static decimal RoundUp(decimal amount, decimal step)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(step);
        if (amount <= 0)
        {
            return 0;
        }

        return Math.Ceiling(amount / step) * step;
    }
}

/// <summary>A quick cash button: the amount in the paid currency and its text ("20.00" or "150,000").</summary>
public sealed record QuickCash(decimal Amount, Currency Currency)
{
    public string Text => Money.FormatAmount(Currency, Amount);

    /// <summary>The cash typed in is this amount (the button shows aqua-tinted).</summary>
    public bool IsSelected { get; init; }
}
