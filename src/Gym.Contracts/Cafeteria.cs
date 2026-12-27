using System.Text.Json.Serialization;

namespace Gym.Contracts;

public sealed record CategoryDto(int Id, string NameEn, string NameAr, int SortOrder, bool IsActive);

public sealed record SaveCategoryRequest(string NameEn, string NameAr, int SortOrder = 0, bool IsActive = true);

/// <summary>
/// An item. <see cref="Stock"/>: on a station in its section's warehouse, from the server in all warehouses. A1:
/// <see cref="Unit"/>; <see cref="IsForSale"/> false: a raw material, never shown on the till; <see cref="TracksStock"/>
/// false: made to order (coffee), selling it needs no stock.
/// </summary>
public sealed record ProductDto(
    int Id,
    string NameEn,
    string NameAr,
    int CategoryId,
    string CategoryNameEn,
    string CategoryNameAr,
    string? Barcode,
    decimal Price,
    [property: JsonConverter(typeof(QuantityJsonConverter))] decimal MinStock,
    bool IsActive,
    [property: JsonConverter(typeof(QuantityJsonConverter))] decimal Stock,
    bool IsLowStock,
    Currency PriceCurrency = Currency.Usd,
    ProductUnit Unit = ProductUnit.Piece,
    bool IsForSale = true,
    bool TracksStock = true)
{
    /// <summary>What the till may sell: the stock, or no limit for an item that does not track stock.</summary>
    [JsonIgnore]
    public decimal SellableStock => TracksStock ? Stock : QuantityRules.Max;
}

/// <summary>A new or edited item. A1: a null <see cref="Unit"/>, <see cref="IsForSale"/> or <see cref="TracksStock"/> keeps the item's (new: piece, for sale, tracked).</summary>
public sealed record SaveProductRequest(
    string NameEn,
    string NameAr,
    int CategoryId,
    decimal Price,
    string? Barcode = null,
    [property: JsonConverter(typeof(QuantityJsonConverter))] decimal MinStock = 0,
    bool IsActive = true,
    ProductUnit? Unit = null,
    bool? IsForSale = null,
    bool? TracksStock = null);

/// <summary>Stock in. <see cref="WarehouseId"/> (A1): null = the station's warehouse, else the cafeteria's.</summary>
public sealed record StockInRequest(int ProductId, [property: JsonConverter(typeof(QuantityJsonConverter))] decimal Quantity, string? Note = null, int? WarehouseId = null);

/// <summary>Give either <see cref="Delta"/> (the change) or <see cref="CountedQuantity"/> (a stocktake).</summary>
public sealed record StockAdjustmentRequest(
    int ProductId,
    [property: JsonConverter(typeof(QuantityJsonConverter))] decimal? Delta = null,
    [property: JsonConverter(typeof(QuantityJsonConverter))] decimal? CountedQuantity = null,
    string? Note = null,
    int? WarehouseId = null);

public sealed record StockLevelDto(
    int ProductId,
    string NameEn,
    string NameAr,
    [property: JsonConverter(typeof(QuantityJsonConverter))] decimal Stock,
    [property: JsonConverter(typeof(QuantityJsonConverter))] decimal MinStock,
    bool IsLow,
    int? WarehouseId = null);

public sealed record StockMovementDto(
    long Id,
    int ProductId,
    string ProductNameEn,
    string ProductNameAr,
    [property: JsonConverter(typeof(QuantityJsonConverter))] decimal Quantity,
    StockMovementType Type,
    long? SaleId,
    string? Note,
    string StaffName,
    DateTime At,
    int? WarehouseId = null);

public sealed record SaleLineRequest(int ProductId, int Quantity);

/// <summary>
/// A sale. <see cref="CashReceived"/> is in the currency of <see cref="Payment"/> (US dollars when it is null). A1:
/// <see cref="SectionId"/> and <see cref="WarehouseId"/> are the PC's (null: the Cafeteria section and its warehouse); with
/// <see cref="OnAccount"/> no cash enters: the amount due is a debt of that person.
/// </summary>
public sealed record CreateSaleRequest(
    string Station,
    IReadOnlyList<SaleLineRequest> Lines,
    decimal? CashReceived = null,
    PaymentRequest? Payment = null,
    int? SectionId = null,
    int? WarehouseId = null,
    OnAccountRequest? OnAccount = null);

public sealed record ReceiptLineDto(int ProductId, string NameEn, string NameAr, int Quantity, decimal UnitPrice, decimal LineTotal);

public sealed record ReceiptDto(
    long Id,
    long Number,
    DateTime At,
    string Station,
    int CashierId,
    string CashierName,
    int? ShiftId,
    IReadOnlyList<ReceiptLineDto> Lines,
    decimal Total,
    decimal? CashReceived,
    decimal? Change,
    Currency Currency = Currency.Usd,
    decimal PaidAmount = 0,
    decimal? ExchangeRate = null,
    Currency PriceCurrency = Currency.Usd,
    string? LocalNumber = null,
    int? PaymentMethodId = null,
    int? SectionId = null,
    int? CashBoxId = null,
    int? WarehouseId = null,
    int? DebtorStaffId = null,
    int? DebtorPersonId = null,
    string? DebtorName = null)
{
    /// <summary>True while the official receipt number is not known yet (a sale made offline on this station).</summary>
    public bool IsProvisional => Number <= 0;

    /// <summary>A1: sold on account: nothing was paid, <see cref="PaidAmount"/> is what <see cref="DebtorName"/> owes for it.</summary>
    public bool IsOnAccount => DebtorName is not null;
}

public sealed record SaleSummaryDto(
    long Id,
    long Number,
    DateTime At,
    string Station,
    int CashierId,
    string CashierName,
    decimal Total,
    int ItemCount,
    Currency Currency = Currency.Usd,
    decimal PaidAmount = 0,
    Currency PriceCurrency = Currency.Usd,
    string? LocalNumber = null,
    int? PaymentMethodId = null,
    string? DebtorName = null)
{
    /// <summary>True while the official receipt number is not known yet (a sale made offline on this station).</summary>
    public bool IsProvisional => Number <= 0;

    /// <summary>A1: sold on account to <see cref="DebtorName"/>.</summary>
    public bool IsOnAccount => DebtorName is not null;
}

/// <summary>
/// Opens a shift. A1: <see cref="Opening"/> is the cash in the box per currency; without it <see cref="OpeningCash"/> (one
/// amount in the input currency, the apps before A1) is used. <see cref="CashBoxId"/>: null = the box of the section of
/// the app (Cafeteria or Reception).
/// </summary>
public sealed record OpenShiftRequest(string Station, decimal OpeningCash = 0, CurrencyAmounts? Opening = null, int? CashBoxId = null);

/// <summary>
/// Closes a shift with the cash counted: <see cref="Counted"/> per currency (A1), or <see cref="ClosingCash"/>, one amount
/// in the shift's currency with the other currency at its value. Handover (A1): <see cref="HandToStaffId"/> takes the box
/// on his name; <see cref="StockCountId"/>: the stock count made at the handover, if any.
/// </summary>
public sealed record CloseShiftRequest(
    decimal? ClosingCash = null, string? Note = null, CurrencyAmounts? Counted = null, int? HandToStaffId = null, int? StockCountId = null);

public sealed record ShiftDto(
    int Id,
    int CashierId,
    string CashierName,
    string Station,
    DateTime OpenedAt,
    DateTime? ClosedAt,
    decimal OpeningCash,
    decimal? ClosingCash,
    string? Note,
    Currency CashCurrency = Currency.Usd,
    bool ClosedOffline = false,
    DateTime? CloseSyncedAt = null,
    int? CashBoxId = null,
    CurrencyAmounts? Opening = null,
    CurrencyAmounts? Counted = null,
    int? HandedToId = null,
    string? HandedTo = null,
    int? StockCountId = null);

public sealed record ProductSalesDto(int ProductId, string NameEn, string NameAr, int Quantity, decimal Total);

/// <summary>
/// A shift's figures, all in the shift's <see cref="ShiftDto.CashCurrency"/> (sales recorded in another currency, from
/// before a change of the input currency, are converted). <see cref="ExpectedCash"/> is the value of the cash only: what
/// was paid by card, by transfer or put on account is not in the drawer. A1: <see cref="Cash"/> has it per currency, and
/// <see cref="CashLines"/> what it is made of (sales, subscriptions, vouchers, transfers, refunds).
/// </summary>
public sealed record ShiftSummaryDto(
    ShiftDto Shift,
    int SaleCount,
    decimal SalesTotal,
    decimal ExpectedCash,
    decimal? CashDifference,
    IReadOnlyList<ProductSalesDto> Products,
    CurrencyTotals? Paid = null,
    ShiftCashDto? Cash = null,
    IReadOnlyList<ShiftCashLineDto>? CashLines = null,
    decimal NonCashTotal = 0,
    decimal OnAccountTotal = 0);

/// <summary>
/// The box during a shift, per currency (A1): <see cref="Expected"/> = opening + in − out = what the box holds, whoever's
/// shift moved it; <see cref="Counted"/> and <see cref="Difference"/> (counted − expected) once it is closed with a count.
/// <see cref="OpeningDifference"/>: what was counted at the opening less what the box held then (null: no difference).
/// <see cref="IsProvisional"/>: a station's own figure, from the movements it knows: say that the server confirms it.
/// </summary>
public sealed record ShiftCashDto(
    CurrencyAmounts Opening, CurrencyAmounts In, CurrencyAmounts Out, CurrencyAmounts Expected, CurrencyAmounts? Counted = null, CurrencyAmounts? Difference = null,
    CurrencyAmounts? OpeningDifference = null, bool IsProvisional = false);

/// <summary>The cash of one kind during a shift, in one currency (signed: out is negative).</summary>
public sealed record ShiftCashLineDto(CashMovementType Type, Currency Currency, decimal Amount, int Count);

/// <summary>A handover (A1): who gave the box to whom, when, and what was expected and counted per currency.</summary>
public sealed record HandoverDto(
    int ShiftId,
    DateTime At,
    string Station,
    int CashBoxId,
    string CashBoxNameEn,
    string CashBoxNameAr,
    int FromStaffId,
    string FromStaff,
    int ToStaffId,
    string ToStaff,
    CurrencyAmounts Expected,
    CurrencyAmounts? Counted,
    CurrencyAmounts? Difference,
    int? StockCountId = null,
    string? Note = null);
