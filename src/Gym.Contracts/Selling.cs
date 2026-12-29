using System.Text.Json.Serialization;

namespace Gym.Contracts;

// The ways of selling, the invoice of a sale and the cake orders (docs/PLAN.md "Selling (Deniz)").

/// <summary>
/// One way an item is sold. <see cref="Quantity"/>: what one count takes from the stock, in the item's unit (by weight: 1, and
/// <see cref="Price"/> is the price of one unit). <see cref="WholesalePrice"/> null: the retail price. A price of 0 is not set yet.
/// </summary>
public sealed record ProductOptionDto(
    int Id,
    int ProductId,
    string NameEn,
    string NameAr,
    ProductOptionKind Kind,
    [property: JsonConverter(typeof(QuantityJsonConverter))] decimal Quantity,
    decimal Price,
    decimal? WholesalePrice = null,
    int SortOrder = 0,
    bool IsActive = true)
{
    /// <summary>For the shared rules (<see cref="SellingRules"/>).</summary>
    public ProductOption ToRules() => new()
    {
        Id = Id, ProductId = ProductId, NameEn = NameEn, NameAr = NameAr, Kind = Kind, Quantity = Quantity, Price = Price, WholesalePrice = WholesalePrice, SortOrder = SortOrder, IsActive = IsActive,
    };
}

/// <summary>A new (<see cref="Id"/> null) or changed way of selling, inside <see cref="SaveProductRequest.Options"/>.</summary>
public sealed record SaveProductOptionRequest(
    int? Id,
    string NameEn,
    string NameAr,
    ProductOptionKind Kind,
    [property: JsonConverter(typeof(QuantityJsonConverter))] decimal Quantity,
    decimal Price,
    decimal? WholesalePrice = null,
    int SortOrder = 0,
    bool IsActive = true);

/// <summary>
/// A sale as a full-page invoice: the buyer's phone, <see cref="Paid"/> what he paid at the sale, and his account before the
/// sale and after it (with that payment). The same figures on every print. Null: paid at once, or not on the server yet.
/// </summary>
public sealed record SaleInvoiceDto(ReceiptDto Sale, string? Phone, decimal Paid, CurrencyAmounts? Before = null, CurrencyAmounts? After = null);

/// <summary>A cake ordered for a day and hour. <see cref="Rest"/>: what is left to pay at the delivery.</summary>
public sealed record CakeOrderDto(
    int Id,
    long Number,
    int PersonId,
    string CustomerName,
    string? Phone,
    int ProductId,
    string ProductNameEn,
    string ProductNameAr,
    int? OptionId,
    string? OptionName,
    int? People,
    string? CakeText,
    string? Note,
    DateTime DueAt,
    decimal Price,
    Currency PriceCurrency,
    decimal Deposit,
    CakeOrderState State,
    DateTime CreatedAt,
    string CreatedBy,
    DateTime? ClosedAt = null,
    string? ClosedBy = null,
    long? SaleId = null,
    long? SaleNumber = null,
    string? CancelReason = null,
    bool DepositKept = false,
    string? Icon = null)
{
    public decimal Rest => Price - Deposit;

    public bool IsOpen => State is CakeOrderState.Ordered or CakeOrderState.Ready;
}

/// <summary>
/// A new or changed order. <see cref="PersonId"/> null: the customer is found by name and phone, or added.
/// <see cref="Deposit"/> only on a new order: a receipt voucher into <see cref="CashBoxId"/> (null: the box of the section),
/// in the currency of the prices. The same <see cref="RequestId"/> again answers with the first order.
/// </summary>
public sealed record SaveCakeOrderRequest(
    string CustomerName,
    string? Phone,
    int ProductId,
    int? OptionId,
    string? OptionName,
    int? People,
    string? CakeText,
    string? Note,
    DateTime DueAt,
    decimal Price,
    decimal Deposit = 0,
    int? PersonId = null,
    int? CashBoxId = null,
    int? SectionId = null,
    Guid? RequestId = null);

/// <summary>
/// The cake is given to the customer: a sale of <see cref="CakeOrderDto.Price"/> on his account, and <see cref="PaidNow"/> of it
/// paid into <see cref="CashBoxId"/> (null: the rest after the deposit; less stays on his account).
/// </summary>
public sealed record DeliverCakeOrderRequest(string Station, decimal? PaidNow = null, int? CashBoxId = null, int? SectionId = null, int? PaymentMethodId = null);

/// <summary>
/// The order is off. <see cref="KeepDeposit"/>: the deposit stays with the shop as income of today; otherwise it is paid back out
/// of <see cref="CashBoxId"/> (null: the box it was put in).
/// </summary>
public sealed record CancelCakeOrderRequest(string Reason, bool KeepDeposit, string Station = "", int? CashBoxId = null, int? SectionId = null);

/// <summary>Which lines of a sale a refund is of, the same on the server, on the forms and in the sample.</summary>
public static class SaleLineRefunds
{
    /// <summary>
    /// How many of each line can still be given back. A refund that names no line (from before the ways of selling) is of the
    /// first lines of its item.
    /// </summary>
    public static IReadOnlyDictionary<long, int> Left(
        IReadOnlyList<(long Id, int ProductId, int Quantity)> lines, IEnumerable<(long? LineId, int ProductId, int Quantity)> given)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(given);
        var left = lines.ToDictionary(l => l.Id, l => l.Quantity);
        foreach (var refund in given.OrderBy(g => g.LineId is null))
        {
            Take(lines, left, refund.LineId, refund.ProductId, refund.Quantity);
        }

        return left;
    }

    /// <summary>
    /// The lines a request means (one that names only the item: its first lines with something left), or null when it asks for
    /// nothing or for more than is left.
    /// </summary>
    public static IReadOnlyList<(long LineId, int Quantity, bool Waste)>? Wanted(
        IReadOnlyList<(long Id, int ProductId, int Quantity)> lines, IReadOnlyDictionary<long, int> left, IReadOnlyList<RefundSaleLineRequest> wanted)
    {
        ArgumentNullException.ThrowIfNull(wanted);
        var rest = left.ToDictionary(l => l.Key, l => l.Value);
        var result = new List<(long, int, bool)>();
        foreach (var line in wanted)
        {
            if (line is null || line.Quantity < 1)
            {
                return null;
            }

            var taken = Take(lines, rest, line.LineId, line.ProductId, line.Quantity);
            if (taken.Sum(t => t.Quantity) != line.Quantity)
            {
                return null;
            }

            result.AddRange(taken.Select(t => (t.LineId, t.Quantity, line.Waste)));
        }

        return result.Count == 0 ? null : result;
    }

    private static List<(long LineId, int Quantity)> Take(
        IReadOnlyList<(long Id, int ProductId, int Quantity)> lines, Dictionary<long, int> left, long? lineId, int productId, int quantity)
    {
        var taken = new List<(long, int)>();
        foreach (var line in lines.Where(l => lineId is { } id ? l.Id == id : l.ProductId == productId))
        {
            var part = Math.Min(left[line.Id], quantity);
            if (part > 0)
            {
                left[line.Id] -= part;
                quantity -= part;
                taken.Add((line.Id, part));
            }
        }

        return taken;
    }
}
