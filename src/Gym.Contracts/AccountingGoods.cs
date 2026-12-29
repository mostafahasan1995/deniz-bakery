using System.Text.Json.Serialization;

namespace Gym.Contracts;

// Accounting (A1): suppliers and purchase bills, what others owe us, warehouses and stock documents, item costs.

/// <summary>A supplier. <see cref="Balance"/> is what we owe him now per currency (negative: our credit with him).</summary>
public sealed record SupplierDto(
    int Id, string Name, string? Phone, string? Note, bool IsActive, CurrencyAmounts OpeningBalance, CurrencyAmounts Balance, int OpenBills = 0);

/// <summary>A new or edited supplier; <see cref="OpeningBalance"/>: what we owed him before the first bill here.</summary>
public sealed record SaveSupplierRequest(string Name, string? Phone = null, string? Note = null, bool IsActive = true, CurrencyAmounts? OpeningBalance = null);

/// <summary>
/// One line of an account statement: + raises the debt, − lowers it, in the debt's currency; <see cref="Balance"/> after it
/// in that currency. <see cref="DocumentId"/> and <see cref="Number"/>: the bill, voucher, sale, refund or payroll.
/// <see cref="ItemsEn"/> and <see cref="ItemsAr"/>: what a sale on account was of.
/// </summary>
public sealed record AccountEntryDto(
    DateOnly Date, DateTime At, AccountEntryKind Kind, Currency Currency, decimal Amount, decimal Balance, long? DocumentId = null, long? Number = null, string? Note = null,
    string? ItemsEn = null, string? ItemsAr = null);

/// <summary>A supplier's account over local days: opening, the entries (oldest first), closing (what we owe).</summary>
public sealed record SupplierStatementDto(
    SupplierDto Supplier, DateOnly From, DateOnly To, CurrencyAmounts Opening, CurrencyAmounts Closing, IReadOnlyList<AccountEntryDto> Entries);

public sealed record PurchaseLineDto(
    int ProductId,
    string NameEn,
    string NameAr,
    ProductUnit Unit,
    [property: JsonConverter(typeof(QuantityJsonConverter))] decimal Quantity,
    decimal UnitCost,
    decimal LineTotal);

/// <summary>
/// A purchase bill or return in the list. <see cref="Remaining"/> = total − paid − returned (negative: a credit with the
/// supplier); a return has no remaining.
/// </summary>
public sealed record PurchaseSummaryDto(
    int Id,
    PurchaseKind Kind,
    long Number,
    int SupplierId,
    string SupplierName,
    string? SupplierBillNo,
    DateOnly Date,
    Currency Currency,
    int WarehouseId,
    int? SectionId,
    int Lines,
    decimal Total,
    decimal Paid,
    decimal Returned,
    CancelledDto? Cancelled = null)
{
    public decimal Remaining => Kind == PurchaseKind.Return || Cancelled is not null ? 0 : Total - Paid - Returned;

    public bool IsPaid => Kind == PurchaseKind.Bill && Cancelled is null && Remaining <= 0;
}

/// <summary>A purchase bill or return with its lines and the vouchers that paid it.</summary>
public sealed record PurchaseBillDto(
    PurchaseSummaryDto Summary,
    IReadOnlyList<PurchaseLineDto> Lines,
    decimal Subtotal,
    decimal Discount,
    string? Note,
    string CreatedBy,
    DateTime CreatedAt,
    IReadOnlyList<VoucherDto> Payments,
    int? ReturnOfId = null,
    decimal? ExchangeRate = null)
{
    public int Id => Summary.Id;

    public decimal Total => Summary.Total;

    public decimal Paid => Summary.Paid;

    public decimal Remaining => Summary.Remaining;
}

public sealed record PurchaseLineRequest(int ProductId, [property: JsonConverter(typeof(QuantityJsonConverter))] decimal Quantity, decimal UnitCost);

/// <summary>What is paid together with the new bill (a payment voucher linked to it).</summary>
public sealed record PurchasePaymentRequest(int CashBoxId, Currency Currency, decimal Amount);

/// <summary>
/// A new bill: its goods enter <see cref="WarehouseId"/>, its total is owed to the supplier in <see cref="Currency"/>.
/// <see cref="SectionId"/>: the section that bears the cost (null: none, its own line in the profit).
/// </summary>
public sealed record CreatePurchaseBillRequest(
    int SupplierId,
    Currency Currency,
    int WarehouseId,
    IReadOnlyList<PurchaseLineRequest> Lines,
    DateOnly? Date = null,
    int? SectionId = null,
    string? SupplierBillNo = null,
    decimal Discount = 0,
    string? Note = null,
    PurchasePaymentRequest? Payment = null,
    Guid? RequestId = null);

/// <summary>
/// Goods given back: stock out of <see cref="WarehouseId"/>, the debt down; with <see cref="BillId"/> that bill's (its
/// currency and section; goods at the bill's own unit cost take their share of its discount off, another cost is taken as typed). Not on a cancelled bill
/// (<c>purchase_cancelled</c>); more than was bought is a warning.
/// </summary>
public sealed record CreatePurchaseReturnRequest(
    int SupplierId,
    Currency Currency,
    int WarehouseId,
    IReadOnlyList<PurchaseLineRequest> Lines,
    int? BillId = null,
    DateOnly? Date = null,
    int? SectionId = null,
    string? Note = null,
    Guid? RequestId = null);

public sealed record PurchaseTotalDto(int? Id, string NameEn, string NameAr, decimal Total);

public sealed record PurchaseItemTotalDto(
    int ProductId, string NameEn, string NameAr, ProductUnit Unit, [property: JsonConverter(typeof(QuantityJsonConverter))] decimal Quantity, decimal Total);

/// <summary>What was bought over local days (bills less returns), in the input currency; <see cref="BySection"/> id null: no section.</summary>
public sealed record PurchasesReportDto(
    DateOnly From,
    DateOnly To,
    Currency Currency,
    int BillCount,
    decimal Total,
    IReadOnlyList<PurchaseTotalDto> BySupplier,
    IReadOnlyList<PurchaseTotalDto> BySection,
    IReadOnlyList<PurchaseItemTotalDto> ByItem);

/// <summary>
/// Who a sale is put on account of: a staff member, a known person, or a new one by <see cref="PersonName"/> and
/// <see cref="PersonPhone"/> (the same name and phone is the same person).
/// </summary>
public sealed record OnAccountRequest(int? StaffId = null, int? PersonId = null, string? PersonName = null, string? PersonPhone = null);

/// <summary>A person who is not staff and may buy on account (never a member account).</summary>
public sealed record PersonDto(int Id, string Name, string? Phone, string? Note, bool IsActive, bool IsTrader = false);

/// <summary><see cref="IsTrader"/> null: stays as it is (new: no trader).</summary>
public sealed record SavePersonRequest(string Name, string? Phone = null, string? Note = null, bool IsActive = true, bool? IsTrader = null);

/// <summary>Someone who owes us (<see cref="Balance"/>, per currency; negative: we owe him): a staff member or a person.</summary>
public sealed record DebtorDto(int? StaffId, int? PersonId, string Name, string? Phone, CurrencyAmounts Balance, DateTime? LastAt = null)
{
    public bool IsStaff => StaffId is not null;
}

public sealed record DebtorStatementDto(
    DebtorDto Debtor, DateOnly From, DateOnly To, CurrencyAmounts Opening, CurrencyAmounts Closing, IReadOnlyList<AccountEntryDto> Entries);

/// <summary>A warehouse. One is marked main (<see cref="IsMain"/>).</summary>
public sealed record WarehouseDto(int Id, string? Code, string NameEn, string NameAr, bool IsMain, int SortOrder, bool IsActive);

/// <summary>A new or edited warehouse; <see cref="IsMain"/> true takes the mark from the other one.</summary>
public sealed record SaveWarehouseRequest(string NameEn, string NameAr, bool IsMain = false, int SortOrder = 0, bool IsActive = true);

public sealed record WarehouseQuantityDto(int WarehouseId, [property: JsonConverter(typeof(QuantityJsonConverter))] decimal Quantity);

/// <summary>
/// An item's stock in each warehouse. <see cref="UnitCost"/>: the last purchase cost, else the typed estimate, in the
/// report's currency (null: unknown, no value). <see cref="StockValue"/>: what the stock is worth, converted once at the
/// end (a gram's cost is less than a cent), so use <see cref="Value"/> and not quantity × cost.
/// </summary>
public sealed record WarehouseStockRowDto(
    int ProductId,
    string NameEn,
    string NameAr,
    int CategoryId,
    ProductUnit Unit,
    bool IsForSale,
    [property: JsonConverter(typeof(QuantityJsonConverter))] decimal MinStock,
    IReadOnlyList<WarehouseQuantityDto> Quantities,
    decimal? UnitCost,
    decimal? StockValue = null)
{
    [JsonConverter(typeof(QuantityJsonConverter))]
    public decimal Total => Quantities.Sum(q => q.Quantity);

    public bool IsLow => Total < MinStock;

    public decimal? Value => StockValue ?? (UnitCost is { } cost ? Math.Round(Total * cost, 2, MidpointRounding.AwayFromZero) : null);

    public decimal QuantityIn(int warehouseId) => Quantities.Where(q => q.WarehouseId == warehouseId).Sum(q => q.Quantity);
}

public sealed record WarehouseStockReportDto(Currency Currency, IReadOnlyList<WarehouseDto> Warehouses, IReadOnlyList<WarehouseStockRowDto> Rows)
{
    public decimal TotalValue => Rows.Sum(r => r.Value ?? 0);
}

public sealed record StockLineRequest(int ProductId, [property: JsonConverter(typeof(QuantityJsonConverter))] decimal Quantity);

/// <summary>
/// One item of a stock document. On a transfer (A2) <see cref="Cost"/> is what the goods cost, in <see cref="CostCurrency"/>
/// (null: unknown), and it moved from <see cref="FromSectionId"/> to <see cref="ToSectionId"/> (null: General; the same: no
/// section gave or got anything).
/// </summary>
public sealed record StockLineDto(
    int ProductId, string NameEn, string NameAr, ProductUnit Unit, [property: JsonConverter(typeof(QuantityJsonConverter))] decimal Quantity,
    decimal? Cost = null, Currency? CostCurrency = null, int? FromSectionId = null, int? ToSectionId = null);

/// <summary>A stock transfer (who gave, who received), or goods taken out (issue, waste) with the reason in <see cref="Note"/>.</summary>
public sealed record StockDocumentDto(
    int Id,
    StockDocumentKind Kind,
    long Number,
    DateOnly Date,
    DateTime At,
    int FromWarehouseId,
    string FromWarehouseNameEn,
    string FromWarehouseNameAr,
    int? ToWarehouseId,
    string? ToWarehouseNameEn,
    string? ToWarehouseNameAr,
    IReadOnlyList<StockLineDto> Lines,
    string CreatedBy,
    int? GivenById = null,
    string? GivenBy = null,
    int? ReceivedById = null,
    string? ReceivedBy = null,
    string? Note = null,
    CancelledDto? Cancelled = null);

public sealed record CreateStockTransferRequest(
    int FromWarehouseId,
    int ToWarehouseId,
    IReadOnlyList<StockLineRequest> Lines,
    int? GivenById = null,
    int? ReceivedById = null,
    DateOnly? Date = null,
    string? Note = null,
    Guid? RequestId = null);

/// <summary>Takes goods out of a warehouse: <see cref="StockDocumentKind.Issue"/> or <see cref="StockDocumentKind.Waste"/>, with a reason.</summary>
public sealed record CreateStockIssueRequest(
    StockDocumentKind Kind, int WarehouseId, IReadOnlyList<StockLineRequest> Lines, string Reason, DateOnly? Date = null, Guid? RequestId = null);

/// <summary>
/// An item's cost: the manager's own estimate (<see cref="Cost"/>, optional), the last purchase cost as a hint, and the
/// margin per unit (<see cref="Margin"/> = price − cost in the price's currency). An estimate only: never used for profit.
/// </summary>
public sealed record ProductCostDto(
    int ProductId,
    string NameEn,
    string NameAr,
    ProductUnit Unit,
    decimal Price,
    Currency PriceCurrency,
    decimal? Cost,
    decimal? LastPurchaseCost = null,
    Currency? LastPurchaseCurrency = null,
    DateOnly? LastPurchasedOn = null)
{
    public decimal? Margin => Cost is { } cost ? Price - cost : null;

    public decimal? MarginPercent => Cost is { } cost && Price > 0 ? Math.Round((Price - cost) / Price * 100m, 1, MidpointRounding.AwayFromZero) : null;
}

/// <summary>The estimated cost of one unit in the input currency (null: none).</summary>
public sealed record SetProductCostRequest(decimal? Cost);

/// <summary>An active staff member by name (A1): to whom a box is handed over, who buys on account.</summary>
public sealed record StaffNameDto(int Id, string FullName);

/// <summary>The section a staff member works in (null: General): where his salary counts in the section profit.</summary>
public sealed record SetStaffSectionRequest(int? SectionId);

/// <summary>
/// What happened to an item in one warehouse, as quantities or as their value. Every field but <see cref="Counted"/> (signed:
/// counts and manual corrections) is positive the way goods normally go. <see cref="Bought"/>: bills and goods entered without one.
/// <see cref="BroughtBack"/>: by customers (refunds). <see cref="Received"/> and <see cref="Sent"/>: from and to other warehouses.
/// </summary>
public sealed record GoodsAmountsDto(
    [property: JsonConverter(typeof(QuantityJsonConverter))] decimal Opening = 0,
    [property: JsonConverter(typeof(QuantityJsonConverter))] decimal Bought = 0,
    [property: JsonConverter(typeof(QuantityJsonConverter))] decimal Received = 0,
    [property: JsonConverter(typeof(QuantityJsonConverter))] decimal BroughtBack = 0,
    [property: JsonConverter(typeof(QuantityJsonConverter))] decimal Sold = 0,
    [property: JsonConverter(typeof(QuantityJsonConverter))] decimal Issued = 0,
    [property: JsonConverter(typeof(QuantityJsonConverter))] decimal Wasted = 0,
    [property: JsonConverter(typeof(QuantityJsonConverter))] decimal ReturnedToSupplier = 0,
    [property: JsonConverter(typeof(QuantityJsonConverter))] decimal Sent = 0,
    [property: JsonConverter(typeof(QuantityJsonConverter))] decimal Counted = 0)
{
    /// <summary>Opening + everything in − everything out.</summary>
    [JsonConverter(typeof(QuantityJsonConverter))]
    public decimal Closing => Opening + Bought + Received + BroughtBack - Sold - Issued - Wasted - ReturnedToSupplier - Sent + Counted;

    /// <summary>Used up: sold (less what customers brought back), issued, wasted, and missing at the counts.</summary>
    [JsonConverter(typeof(QuantityJsonConverter))]
    public decimal Consumed => Sold - BroughtBack + Issued + Wasted + Math.Max(0, -Counted);

    public bool IsZero => Opening == 0 && Bought == 0 && Received == 0 && BroughtBack == 0 && Sold == 0 && Issued == 0 && Wasted == 0
                          && ReturnedToSupplier == 0 && Sent == 0 && Counted == 0;

    public GoodsAmountsDto Plus(GoodsAmountsDto other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return new GoodsAmountsDto(
            Opening + other.Opening, Bought + other.Bought, Received + other.Received, BroughtBack + other.BroughtBack, Sold + other.Sold, Issued + other.Issued,
            Wasted + other.Wasted, ReturnedToSupplier + other.ReturnedToSupplier, Sent + other.Sent, Counted + other.Counted);
    }

    /// <summary>Every field through <paramref name="value"/> (a quantity to its value); the closing still follows from them.</summary>
    public GoodsAmountsDto Select(Func<decimal, decimal> value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new GoodsAmountsDto(
            value(Opening), value(Bought), value(Received), value(BroughtBack), value(Sold), value(Issued), value(Wasted), value(ReturnedToSupplier), value(Sent), value(Counted));
    }
}

/// <summary>
/// One item of the goods movement report. <see cref="UnitCost"/>: the last purchase cost, else the typed estimate, in the
/// report's currency; null: unknown, so no <see cref="Value"/>. <see cref="ReceivedFrom"/>: the warehouses
/// <see cref="GoodsAmountsDto.Received"/> came from.
/// </summary>
public sealed record GoodsMovementRowDto(
    int ProductId,
    string NameEn,
    string NameAr,
    int CategoryId,
    ProductUnit Unit,
    bool IsForSale,
    GoodsAmountsDto Quantity,
    decimal? UnitCost,
    GoodsAmountsDto? Value,
    IReadOnlyList<WarehouseQuantityDto> ReceivedFrom);

/// <summary>The goods movement of one warehouse over local days: every item that has stock or moved. <see cref="TotalValue"/>: the rows' values added up.</summary>
public sealed record GoodsMovementReportDto(
    DateOnly From, DateOnly To, Currency Currency, WarehouseDto Warehouse, IReadOnlyList<GoodsMovementRowDto> Rows, GoodsAmountsDto TotalValue)
{
    /// <summary>What was used up in all: the sum of the items (one item found again does not hide another one missing).</summary>
    public decimal ConsumedValue => Rows.Sum(r => r.Value?.Consumed ?? 0);
}

/// <summary>Where each kind of stock movement belongs in the goods movement report (shared by the server and the sample).</summary>
public static class GoodsMovementRules
{
    /// <summary>The amounts of an item from its stock before the period and the sum of its movements per type in it (signed, as stored).</summary>
    public static GoodsAmountsDto Of(decimal opening, IEnumerable<(StockMovementType Type, decimal Quantity)> movements)
    {
        ArgumentNullException.ThrowIfNull(movements);
        var sums = movements.GroupBy(m => m.Type).ToDictionary(g => g.Key, g => g.Sum(m => m.Quantity));
        decimal Sum(params StockMovementType[] types) => types.Sum(t => sums.GetValueOrDefault(t));
        return new GoodsAmountsDto(
            opening,
            Bought: Sum(StockMovementType.StockIn, StockMovementType.Purchase),
            Received: Sum(StockMovementType.TransferIn),
            BroughtBack: Sum(StockMovementType.SaleReturn),
            Sold: -Sum(StockMovementType.Sale),
            Issued: -Sum(StockMovementType.Issue),
            Wasted: -Sum(StockMovementType.Waste),
            ReturnedToSupplier: -Sum(StockMovementType.PurchaseReturn),
            Sent: -Sum(StockMovementType.TransferOut),
            Counted: Sum(StockMovementType.Adjustment, StockMovementType.CountAdjustment));
    }
}
