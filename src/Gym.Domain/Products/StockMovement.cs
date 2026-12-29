namespace Gym.Domain;

public enum StockMovementType
{
    StockIn = 0,
    Sale = 1,
    Adjustment = 2,

    /// <summary>A stock count was applied (H2): counted − the quantity at the count's start, with the count's note.</summary>
    CountAdjustment = 3,

    /// <summary>A purchase bill (A1; negative: the bill was cancelled).</summary>
    Purchase = 4,

    /// <summary>Goods given back to the supplier (A1).</summary>
    PurchaseReturn = 5,

    /// <summary>To another warehouse (A1).</summary>
    TransferOut = 6,

    /// <summary>From another warehouse (A1).</summary>
    TransferIn = 7,

    /// <summary>Taken out for use (A1).</summary>
    Issue = 8,

    /// <summary>Thrown away (A1).</summary>
    Waste = 9,

    /// <summary>A refunded sale's goods came back (A1).</summary>
    SaleReturn = 10,
}

/// <summary>Every stock change is one row. Current stock = sum of <see cref="Quantity"/>.</summary>
public class StockMovement
{
    public const int NoteMaxLength = 500;

    public long Id { get; set; }

    public int ProductId { get; set; }

    public Product? Product { get; set; }

    /// <summary>Positive for stock-in, negative for a sale, either sign for an adjustment.</summary>
    public decimal Quantity { get; set; }

    /// <summary>The warehouse it changed (A1; everything before A1 was in the cafeteria's).</summary>
    public int WarehouseId { get; set; } = AccountingIds.CafeteriaWarehouse;

    public StockMovementType Type { get; set; }

    public long? SaleId { get; set; }

    public Sale? Sale { get; set; }

    public string? Note { get; set; }

    public int StaffId { get; set; }

    public StaffMember? Staff { get; set; }

    public DateTime At { get; set; }
}

/// <summary>A sale line asks for more than the current stock.</summary>
public sealed class InsufficientStockException(IReadOnlyList<StockShortage> shortages)
    : DomainException(
        "insufficient_stock",
        "Not enough stock: " + string.Join(", ", shortages.Select(s => $"{s.ProductName} (in stock {s.Available}, requested {s.Requested})")) + ".",
        new Dictionary<string, object?> { ["shortages"] = shortages })
{
    public IReadOnlyList<StockShortage> Shortages { get; } = shortages;
}

public sealed record StockShortage(int ProductId, string ProductName, decimal Available, decimal Requested);

/// <summary>
/// Stock rules. Decision (step 2.2, the owner can change it): stock never goes below zero. A sale line that
/// asks for more than the current stock is refused with a clear error, and so is an adjustment that would
/// leave a negative stock.
/// </summary>
public static class StockRules
{
    public static bool IsLow(decimal currentStock, decimal minStock) => currentStock < minStock;

    /// <summary>How much of <paramref name="sold"/> is above the recorded stock: 8 in stock, 10 sold: 2; at −2, 1 more sold: 1.</summary>
    public static decimal Unrecorded(decimal currentStock, decimal sold) => QuantityRules.Trim(Math.Max(0, sold - Math.Max(0, currentStock)));

    /// <summary>Throws <see cref="InsufficientStockException"/> listing every line that asks for more than is in stock.</summary>
    public static void EnsureAvailable(IEnumerable<(Product Product, decimal Available, decimal Requested)> lines)
    {
        var shortages = lines
            .Where(l => l.Requested > l.Available)
            .Select(l => new StockShortage(l.Product.Id, l.Product.NameEn, QuantityRules.Trim(Math.Max(l.Available, 0)), l.Requested))
            .ToList();
        if (shortages.Count > 0)
        {
            throw new InsufficientStockException(shortages);
        }
    }

    /// <summary>
    /// Validates an adjustment and returns the quantity delta to store. <paramref name="allowNegative"/>: a change made
    /// offline on a cafeteria PC may leave the stock below zero (the owner's rule for offline work; the admin is alerted).
    /// </summary>
    public static decimal AdjustmentDelta(decimal currentStock, decimal? delta, decimal? countedQuantity, bool allowNegative = false)
    {
        if (delta.HasValue == countedQuantity.HasValue)
        {
            throw new DomainException("invalid_adjustment", "Give either the change (delta) or the counted quantity.");
        }

        var change = countedQuantity.HasValue ? countedQuantity.Value - currentStock : delta.GetValueOrDefault();
        if (countedQuantity is < 0 || (!allowNegative && currentStock + change < 0))
        {
            throw new DomainException(
                "negative_stock",
                $"The stock cannot go below zero (in stock {QuantityRules.Trim(currentStock)}, change {QuantityRules.Trim(change)}).");
        }

        return change;
    }
}
