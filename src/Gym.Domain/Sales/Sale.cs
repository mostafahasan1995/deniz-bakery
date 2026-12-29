namespace Gym.Domain;

/// <summary>One cafeteria sale (a receipt). Paid in cash.</summary>
public class Sale
{
    public const int MaxLineQuantity = 10_000;
    public const int LocalNumberMaxLength = 32;

    public long Id { get; set; }

    /// <summary>
    /// The official receipt number from the server's database sequence. On a station's local database a sale made offline
    /// has a provisional negative number until the server's copy arrives.
    /// </summary>
    public long Number { get; set; }

    /// <summary>
    /// The station's own receipt number (e.g. <c>7KQ2-00042</c>: the station code and its counter), given at once on the
    /// cafeteria PC, also offline, and printed on an offline receipt. The server keeps it, so the official
    /// <see cref="Number"/> stays linked to the printed one. Null for a sale made without a station number.
    /// </summary>
    public string? LocalNumber { get; set; }

    public string Station { get; set; } = "";

    public int CashierId { get; set; }

    public StaffMember? Cashier { get; set; }

    public int? ShiftId { get; set; }

    public Shift? Shift { get; set; }

    public DateTime At { get; set; }

    /// <summary>The sum of the line totals in <see cref="PriceCurrency"/>: the sale's value.</summary>
    public decimal Total { get; set; }

    /// <summary>The currency of the prices and <see cref="Total"/>: the products' price currency at the time of the sale.</summary>
    public Currency PriceCurrency { get; set; } = Currency.Usd;

    /// <summary>The currency the customer paid in.</summary>
    public Currency Currency { get; set; } = Currency.Usd;

    /// <summary>The amount due in <see cref="Currency"/>: the total in dollars, or in pounds (rounded) at <see cref="ExchangeRate"/>.</summary>
    public decimal PaidAmount { get; set; }

    /// <summary>The rate used (pounds for 1 dollar); null when no rate existed yet, or for prices in pounds.</summary>
    public decimal? ExchangeRate { get; set; }

    /// <summary>Cash handed over by the customer in <see cref="Currency"/>, if the cashier typed it.</summary>
    public decimal? CashReceived { get; set; }

    /// <summary>How the customer paid (H2, <c>payment_methods</c>); null: cash.</summary>
    public int? PaymentMethodId { get; set; }

    /// <summary>The section that sold it (A1; null: before A1, the cafeteria).</summary>
    public int? SectionId { get; set; }

    /// <summary>The box the money went to (A1; null: before A1, or on account).</summary>
    public int? CashBoxId { get; set; }

    /// <summary>Where the goods came from (A1; null: before A1, the cafeteria warehouse).</summary>
    public int? WarehouseId { get; set; }

    /// <summary>On account of a staff member (A1): nothing was paid, <see cref="PaidAmount"/> is what he owes for it.</summary>
    public int? DebtorStaffId { get; set; }

    /// <summary>On account of another person (A1).</summary>
    public int? DebtorPersonId { get; set; }

    /// <summary>The name of the one it is on account of (A1).</summary>
    public string? DebtorName { get; set; }

    public bool IsOnAccount => DebtorName is not null;

    /// <summary>
    /// On account: what he paid at the sale itself, in <see cref="Currency"/> (null: nothing). The whole sale is his debt and
    /// this a receipt voucher, saved together.
    /// </summary>
    public decimal? PaidNow { get; set; }

    public List<SaleLine> Lines { get; set; } = [];

    /// <summary>The change in <see cref="Currency"/>.</summary>
    public decimal? Change => CashReceived - PaidAmount;

    /// <summary>
    /// Adds a line at the product's current price. All lines are in one currency (the first line's); a product in
    /// another currency (the input currency changed during the sale) is refused with <c>prices_changed</c>.
    /// </summary>
    public SaleLine AddLine(Product product, int quantity)
    {
        ArgumentNullException.ThrowIfNull(product);
        return AddLine(product, quantity, product.Price, product.PriceCurrency);
    }

    /// <summary>
    /// Adds a line at a given price: a sale made offline on a cafeteria PC keeps the price the customer was charged (the
    /// station's price at that moment), even when the admin changed it before the sale reached the server.
    /// </summary>
    public SaleLine AddLine(Product product, int quantity, decimal unitPrice, Currency priceCurrency) =>
        AddLine(product, quantity, new SoldAs(1, null, unitPrice), null, priceCurrency);

    /// <summary>
    /// Adds a line of one way of selling: <paramref name="quantity"/> counts, each at <see cref="SoldAs.UnitPrice"/>, each taking
    /// <see cref="SoldAs.PackQuantity"/> from the stock.
    /// </summary>
    public SaleLine AddLine(Product product, int quantity, SoldAs sold, int? optionId, Currency priceCurrency)
    {
        ArgumentNullException.ThrowIfNull(sold);
        ArgumentNullException.ThrowIfNull(product);
        if (quantity is < 1 or > MaxLineQuantity)
        {
            throw new DomainException("invalid_quantity", $"The quantity must be 1 to {MaxLineQuantity}.");
        }

        if (Lines.Count == 0)
        {
            PriceCurrency = priceCurrency;
        }
        else if (priceCurrency != PriceCurrency)
        {
            throw new ConflictException("prices_changed", "The prices were just converted to another currency: load the items again.");
        }

        var line = new SaleLine
        {
            ProductId = product.Id,
            Product = product,
            Quantity = quantity,
            UnitPrice = sold.UnitPrice,
            LineTotal = checked(sold.UnitPrice * quantity),
            OptionId = optionId,
            OptionName = sold.OptionName,
            PackQuantity = sold.PackQuantity,
        };
        Lines.Add(line);
        Total = checked(Total + line.LineTotal);
        return line;
    }

    /// <summary>
    /// Sets how the customer pays (after the lines are added): the currency, the amount due in it, the rate, and the
    /// cash handed over in that currency (optional; not less than the amount due).
    /// </summary>
    public void SetPayment(PaymentAmount payment, decimal? cashReceived)
    {
        ArgumentNullException.ThrowIfNull(payment);
        if (cashReceived is { } cash && cash < payment.Amount)
        {
            throw new DomainException("cash_received_too_low", $"The cash received ({cash}) is less than the amount due ({payment.Amount}).");
        }

        if (payment.PriceCurrency != PriceCurrency)
        {
            throw new ConflictException("prices_changed", "The prices were just converted to another currency: load the items again.");
        }

        Currency = payment.Currency;
        PaidAmount = payment.Amount;
        ExchangeRate = payment.SypPerUsd;
        CashReceived = cashReceived;
    }

    /// <summary>Paid in the price currency at the total (no rate).</summary>
    public void SetCashReceived(decimal? cashReceived) => SetPayment(new PaymentAmount(PriceCurrency, Total, null, PriceCurrency), cashReceived);
}

public class SaleLine
{
    public long Id { get; set; }

    public long SaleId { get; set; }

    public Sale? Sale { get; set; }

    public int ProductId { get; set; }

    public Product? Product { get; set; }

    /// <summary>How many were sold, always whole: pieces, boxes, or 1 for a weight.</summary>
    public int Quantity { get; set; }

    /// <summary>The way it was sold (null: by the piece).</summary>
    public int? OptionId { get; set; }

    public ProductOption? Option { get; set; }

    /// <summary>What was sold, kept as text: the way's name, the weight, or as the cashier typed it.</summary>
    public string? OptionName { get; set; }

    /// <summary>The goods of one count in the item's unit; 0: no goods at all (a kept deposit).</summary>
    public decimal PackQuantity { get; set; } = 1;

    /// <summary>What the line took from the stock.</summary>
    public decimal Goods => Quantity * PackQuantity;

    /// <summary>
    /// How much of <see cref="Goods"/> was above the recorded stock at that moment (8 in stock, 10 sold: 2): goods or a return
    /// nobody entered, goods that are not the shop's, or a mistake. History: never changed later.
    /// </summary>
    public decimal Unrecorded { get; set; }

    /// <summary>The price of one count at the time of the sale (in the sale's <see cref="Sale.PriceCurrency"/>).</summary>
    public decimal UnitPrice { get; set; }

    public decimal LineTotal { get; set; }
}
