namespace Gym.Domain;

/// <summary>A place goods are kept. An item's stock is counted per warehouse. Synced to the cafeteria PCs.</summary>
public class Warehouse
{
    public int Id { get; set; }

    public string? Code { get; set; }

    public string NameEn { get; set; } = "";

    public string NameAr { get; set; } = "";

    /// <summary>The main one (exactly one; the manager can mark another).</summary>
    public bool IsMain { get; set; }

    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;

    public static IReadOnlyList<Warehouse> Defaults() =>
    [
        new() { Id = AccountingIds.MainWarehouse, Code = AccountingCodes.Main, NameEn = "Main warehouse", NameAr = "المستودع الرئيسي", IsMain = true, SortOrder = 1 },
        new() { Id = AccountingIds.BarWarehouse, Code = AccountingCodes.Bar, NameEn = "Bar warehouse", NameAr = "مستودع البار", SortOrder = 2 },
        new() { Id = AccountingIds.CafeteriaWarehouse, Code = AccountingCodes.Cafeteria, NameEn = "Cafeteria warehouse", NameAr = "مستودع الكافتيريا", SortOrder = 3 },
    ];
}

/// <summary>A stock transfer, issue or waste. Server only (its stock movements reach the tills by the sync).</summary>
public class StockDocument : ICancellable, IRequested
{
    public Guid? RequestId { get; set; }

    public int Id { get; set; }

    public StockDocumentKind Kind { get; set; }

    public long Number { get; set; }

    public DateOnly Date { get; set; }

    public DateTime At { get; set; }

    public int FromWarehouseId { get; set; }

    public int? ToWarehouseId { get; set; }

    public string? Note { get; set; }

    public int? GivenById { get; set; }

    public int? ReceivedById { get; set; }

    public int CreatedById { get; set; }

    public DateTime? CancelledAt { get; set; }

    public int? CancelledById { get; set; }

    public string? CancelReason { get; set; }

    public List<StockDocumentLine> Lines { get; set; } = [];
}

public class StockDocumentLine
{
    public int Id { get; set; }

    public int DocumentId { get; set; }

    public int ProductId { get; set; }

    public Product? Product { get; set; }

    public decimal Quantity { get; set; }

    // A2, a transfer only: the cost that moved with the goods, fixed when it was made, so a later price or rate never moves an old month.

    /// <summary>What one unit cost (null: unknown, or a transfer from before A2).</summary>
    public decimal? UnitCost { get; set; }

    /// <summary>What the whole line cost, in <see cref="CostCurrency"/> at <see cref="CostRate"/>.</summary>
    public decimal? CostAmount { get; set; }

    public Currency? CostCurrency { get; set; }

    public decimal? CostRate { get; set; }

    /// <summary>The section that had borne the cost (null: General).</summary>
    public int? FromSectionId { get; set; }

    /// <summary>The section that bears it now (null: General).</summary>
    public int? ToSectionId { get; set; }
}

/// <summary>The manager's own estimate of what one unit of an item costs. Server only: the tills never get it.</summary>
public class ProductCost
{
    public int ProductId { get; set; }

    public decimal Cost { get; set; }

    public Currency Currency { get; set; }

    public DateTime UpdatedAt { get; set; }
}

/// <summary>A supplier; what we owe him = opening + bills − returns − payments. Server only.</summary>
public class Supplier
{
    public const int NameMaxLength = 200;
    public const int PhoneMaxLength = 32;
    public const int NoteMaxLength = 500;

    public int Id { get; set; }

    public string Name { get; set; } = "";

    public string? Phone { get; set; }

    public string? Note { get; set; }

    public bool IsActive { get; set; } = true;

    public decimal OpeningUsd { get; set; }

    public decimal OpeningSyp { get; set; }

    public DateTime CreatedAt { get; set; }
}

/// <summary>A purchase bill, or goods given back (<see cref="PurchaseKind.Return"/>). Server only.</summary>
public class Purchase : ICancellable, IRequested
{
    public Guid? RequestId { get; set; }

    public const int SupplierBillNoMaxLength = 64;
    public const int NoteMaxLength = 500;

    public int Id { get; set; }

    public PurchaseKind Kind { get; set; }

    public long Number { get; set; }

    public int SupplierId { get; set; }

    public Supplier? Supplier { get; set; }

    public string? SupplierBillNo { get; set; }

    public DateOnly Date { get; set; }

    public Currency Currency { get; set; }

    public decimal? ExchangeRate { get; set; }

    public int WarehouseId { get; set; }

    /// <summary>The section that bears the cost (null: none).</summary>
    public int? SectionId { get; set; }

    public decimal Discount { get; set; }

    public decimal Total { get; set; }

    public string? Note { get; set; }

    /// <summary>A return: the bill it belongs to.</summary>
    public int? ReturnOfId { get; set; }

    public int CreatedById { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? CancelledAt { get; set; }

    public int? CancelledById { get; set; }

    public string? CancelReason { get; set; }

    public List<PurchaseLine> Lines { get; set; } = [];
}

public class PurchaseLine
{
    public int Id { get; set; }

    public int PurchaseId { get; set; }

    public int ProductId { get; set; }

    public Product? Product { get; set; }

    public decimal Quantity { get; set; }

    /// <summary>In the bill's currency, up to 4 decimals (a gram costs little).</summary>
    public decimal UnitCost { get; set; }

    public decimal LineTotal { get; set; }
}

/// <summary>Someone who is not staff and may buy on account. Synced to the cafeteria PCs (to choose him offline).</summary>
public class Person
{
    public const int NameMaxLength = 200;
    public const int PhoneMaxLength = 32;
    public const int NoteMaxLength = 500;

    public int Id { get; set; }

    public string Name { get; set; } = "";

    public string? Phone { get; set; }

    public string? Note { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>A trader: the wholesale prices apply to what he buys.</summary>
    public bool IsTrader { get; set; }
}

/// <summary>
/// One change of what a staff member or a person owes us, in the debt's currency (+ raises it). Never changed or deleted: a
/// cancelled voucher gets a reversing row. Server only.
/// </summary>
public class DebtMovement
{
    public const int NoteMaxLength = 300;

    public long Id { get; set; }

    public int? StaffId { get; set; }

    public int? PersonId { get; set; }

    public DateOnly Date { get; set; }

    public DateTime At { get; set; }

    public AccountEntryKind Kind { get; set; }

    public Currency Currency { get; set; }

    public decimal Amount { get; set; }

    public long? SaleId { get; set; }

    public int? VoucherId { get; set; }

    public int? RefundId { get; set; }

    public int? PayrollRunId { get; set; }

    public long? Number { get; set; }

    public string? Note { get; set; }

    public long? ReversesId { get; set; }
}

/// <summary>What the manager chose to take of a staff member's debt in a month's payroll (no row: all of it, up to the net pay). Server only.</summary>
public class PayrollDebt
{
    public int Id { get; set; }

    public int Year { get; set; }

    public int Month { get; set; }

    public int StaffId { get; set; }

    public decimal Amount { get; set; }

    public Currency Currency { get; set; }
}

/// <summary>Money given back for a sale or a subscription. Server only.</summary>
public class Refund : IRequested
{
    public Guid? RequestId { get; set; }

    public int Id { get; set; }

    public RefundKind Kind { get; set; }

    public long Number { get; set; }

    public DateOnly Date { get; set; }

    public DateTime At { get; set; }

    public Currency Currency { get; set; }

    public decimal Amount { get; set; }

    public decimal? ExchangeRate { get; set; }

    public string Reason { get; set; } = "";

    /// <summary>The box the money left; null: the sale was on account, the debt went down.</summary>
    public int? CashBoxId { get; set; }

    public long? SaleId { get; set; }

    public int? SubscriptionId { get; set; }

    public DateOnly? EndedOn { get; set; }

    public int CreatedById { get; set; }

    public List<RefundLine> Lines { get; set; } = [];
}

public class RefundLine
{
    public int Id { get; set; }

    public int RefundId { get; set; }

    public int ProductId { get; set; }

    public Product? Product { get; set; }

    /// <summary>The line of the sale (null: a refund from before the ways of selling, by item).</summary>
    public long? SaleLineId { get; set; }

    public int Quantity { get; set; }

    public decimal Amount { get; set; }

    public bool Waste { get; set; }
}
