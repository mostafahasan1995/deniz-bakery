namespace Gym.Domain;

/// <summary>The fixed ids of the built-in sections, boxes and warehouses (made by the migration; they cannot be deleted).</summary>
public static class AccountingIds
{
    public const int ReceptionSection = 1;
    public const int BarSection = 2;
    public const int CafeteriaSection = 3;

    public const int MainWarehouse = 1;
    public const int BarWarehouse = 2;
    public const int CafeteriaWarehouse = 3;

    public const int MainBox = 1;
    public const int ReceptionBox = 2;
    public const int BarBox = 3;
    public const int CafeteriaBox = 4;
    public const int BankBox = 5;
}

/// <summary>A record that is cancelled with a reason and stays (a voucher, a transfer, a bill, a stock document).</summary>
public interface ICancellable
{
    DateTime? CancelledAt { get; set; }

    int? CancelledById { get; set; }

    string? CancelReason { get; set; }
}

/// <summary>A document the app makes with an id of its own (one per form), so sending it twice records it once.</summary>
public interface IRequested
{
    int Id { get; }

    Guid? RequestId { get; set; }
}

public static class CancelRules
{
    public const int ReasonMaxLength = 300;

    /// <summary>Marks the record; <c>already_cancelled</c> the second time, <c>reason_required</c> without a reason.</summary>
    public static void Cancel(ICancellable record, string? reason, int staffId, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (record.CancelledAt is not null)
        {
            throw new ConflictException("already_cancelled", "This was already cancelled.");
        }

        record.CancelReason = Reason(reason, "Write why it is cancelled.");
        record.CancelledAt = nowUtc;
        record.CancelledById = staffId;
    }

    public static string Reason(string? reason, string message)
    {
        var text = reason?.Trim();
        return string.IsNullOrEmpty(text) ? throw new DomainException("reason_required", message)
            : text.Length > ReasonMaxLength ? throw new DomainException("validation", $"The reason can be at most {ReasonMaxLength} characters.")
            : text;
    }
}

/// <summary>A part of the gym with its own money and goods. Synced to the stations.</summary>
public class Section
{
    public const int NameMaxLength = 64;
    public const int CodeMaxLength = 32;

    public int Id { get; set; }

    /// <summary>The built-in sections' key (<see cref="AccountingCodes"/>); null for one the manager added.</summary>
    public string? Code { get; set; }

    public string NameEn { get; set; } = "";

    public string NameAr { get; set; } = "";

    /// <summary>Where its sales take the goods from (null: the cafeteria's).</summary>
    public int? WarehouseId { get; set; }

    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;

    public static IReadOnlyList<Section> Defaults() =>
    [
        new() { Id = AccountingIds.ReceptionSection, Code = AccountingCodes.Reception, NameEn = "Reception", NameAr = "الاستقبال", SortOrder = 1 },
        new() { Id = AccountingIds.BarSection, Code = AccountingCodes.Bar, NameEn = "Bar", NameAr = "البار", WarehouseId = AccountingIds.BarWarehouse, SortOrder = 2 },
        new()
        {
            Id = AccountingIds.CafeteriaSection, Code = AccountingCodes.Cafeteria, NameEn = "Cafeteria", NameAr = "الكافتيريا",
            WarehouseId = AccountingIds.CafeteriaWarehouse, SortOrder = 3,
        },
    ];
}

/// <summary>
/// A cash box or a bank account. What it holds is the sum of its <see cref="CashMovement"/>s, per currency, never a stored
/// number. Synced to the stations.
/// </summary>
public class CashBox
{
    public int Id { get; set; }

    public string? Code { get; set; }

    public string NameEn { get; set; } = "";

    public string NameAr { get; set; } = "";

    public CashBoxKind Kind { get; set; }

    public int? SectionId { get; set; }

    /// <summary>The staff member who holds it now (a handover changes it).</summary>
    public int? HolderId { get; set; }

    public bool IsActive { get; set; } = true;

    public static IReadOnlyList<CashBox> Defaults() =>
    [
        new() { Id = AccountingIds.MainBox, Code = AccountingCodes.Main, NameEn = "Main box", NameAr = "الصندوق الرئيسي" },
        new() { Id = AccountingIds.ReceptionBox, Code = AccountingCodes.Reception, NameEn = "Reception box", NameAr = "صندوق الاستقبال", SectionId = AccountingIds.ReceptionSection },
        new() { Id = AccountingIds.BarBox, Code = AccountingCodes.Bar, NameEn = "Bar box", NameAr = "صندوق البار", SectionId = AccountingIds.BarSection },
        new() { Id = AccountingIds.CafeteriaBox, Code = AccountingCodes.Cafeteria, NameEn = "Cafeteria box", NameAr = "صندوق الكافتيريا", SectionId = AccountingIds.CafeteriaSection },
        new() { Id = AccountingIds.BankBox, Code = AccountingCodes.Bank, NameEn = "Bank", NameAr = "البنك", Kind = CashBoxKind.Bank },
    ];
}

/// <summary>
/// One amount in (+) or out (−) of a box, in the currency really taken. Never changed or deleted: a mistake gets a
/// reversing row (<see cref="ReversesId"/>). The stations keep the ones of the shifts and of the sections' own boxes.
/// </summary>
public class CashMovement
{
    public const int NoteMaxLength = 300;

    public long Id { get; set; }

    public int CashBoxId { get; set; }

    /// <summary>The day it counts on in the statements (a voucher can have an earlier date than <see cref="At"/>).</summary>
    public DateOnly Day { get; set; }

    public DateTime At { get; set; }

    public CashMovementType Type { get; set; }

    public Currency Currency { get; set; }

    public decimal Amount { get; set; }

    /// <summary>Pounds for 1 dollar when it was recorded, if a rate existed.</summary>
    public decimal? ExchangeRate { get; set; }

    public int StaffId { get; set; }

    public string? Note { get; set; }

    /// <summary>The number of the receipt, voucher, transfer or refund.</summary>
    public long? Number { get; set; }

    /// <summary>The shift that was open on the box (its expected cash).</summary>
    public int? ShiftId { get; set; }

    public long? SaleId { get; set; }

    public int? SubscriptionId { get; set; }

    public int? VoucherId { get; set; }

    public int? TransferId { get; set; }

    public long? ExpenseId { get; set; }

    public int? PayrollRunId { get; set; }

    public int? RefundId { get; set; }

    /// <summary>The collection that counted or emptied the box (A2); also on a difference that keeps its count (<see cref="AdjustsId"/>).</summary>
    public int? CollectionId { get; set; }

    public long? ReversesId { get; set; }

    /// <summary>
    /// On a count difference: the movement that reached the server after a count of the box although it was made before it.
    /// The counted cash already had it, so this row takes it out again at the time of the count.
    /// </summary>
    public long? AdjustsId { get; set; }

    public CashMovement? Adjusts { get; set; }

    /// <summary>The movement that takes this one back, now.</summary>
    public CashMovement Reversal(int staffId, string reason, DateOnly day, DateTime nowUtc, int? shiftId) => new()
    {
        CashBoxId = CashBoxId,
        Day = day,
        At = nowUtc,
        Type = Type,
        Currency = Currency,
        Amount = -Amount,
        ExchangeRate = ExchangeRate,
        StaffId = staffId,
        Note = reason,
        Number = Number,
        ShiftId = shiftId,
        SaleId = SaleId,
        SubscriptionId = SubscriptionId,
        VoucherId = VoucherId,
        TransferId = TransferId,
        ExpenseId = ExpenseId,
        PayrollRunId = PayrollRunId,
        RefundId = RefundId,
        CollectionId = CollectionId,
        ReversesId = Id,
    };
}

/// <summary>Money moved between two boxes (two movements). Server only.</summary>
public class CashTransfer : ICancellable, IRequested
{
    public Guid? RequestId { get; set; }

    public int Id { get; set; }

    public long Number { get; set; }

    public DateOnly Date { get; set; }

    public DateTime At { get; set; }

    public int FromBoxId { get; set; }

    public int ToBoxId { get; set; }

    public Currency Currency { get; set; }

    public decimal Amount { get; set; }

    public string? Note { get; set; }

    public int CreatedById { get; set; }

    public DateTime? CancelledAt { get; set; }

    public int? CancelledById { get; set; }

    public string? CancelReason { get; set; }
}

/// <summary>
/// The boxes counted and emptied into one box by management (A2, "تفريغ الصناديق"): one record with its own number; its
/// amounts are cash movements (the differences, what was taken). A line whose count was typed is a count of its box. Server only.
/// </summary>
public class CashCollection : ICancellable, IRequested
{
    public Guid? RequestId { get; set; }

    public int Id { get; set; }

    public long Number { get; set; }

    public DateOnly Date { get; set; }

    /// <summary>When the boxes were counted.</summary>
    public DateTime At { get; set; }

    public int ToBoxId { get; set; }

    /// <summary>Who took the money.</summary>
    public int TakenById { get; set; }

    public string? Note { get; set; }

    public int CreatedById { get; set; }

    public DateTime? CancelledAt { get; set; }

    public int? CancelledById { get; set; }

    public string? CancelReason { get; set; }

    public List<CashCollectionLine> Lines { get; set; } = [];
}

/// <summary>One box of a collection, per currency: what the system had, what was counted, what was taken.</summary>
public class CashCollectionLine
{
    public int Id { get; set; }

    public int CollectionId { get; set; }

    public CashCollection? Collection { get; set; }

    public int CashBoxId { get; set; }

    public decimal BalanceUsd { get; set; }

    public decimal BalanceSyp { get; set; }

    /// <summary>Somebody typed what was in the box. False: the counted amounts only repeat the balance; it is no count of the box.</summary>
    public bool WasCounted { get; set; }

    public decimal CountedUsd { get; set; }

    public decimal CountedSyp { get; set; }

    public decimal TakenUsd { get; set; }

    public decimal TakenSyp { get; set; }

    /// <summary>Whose shift was open on the box, else who closed the last one.</summary>
    public int? StaffId { get; set; }

    /// <summary>The shift that was open.</summary>
    public int? ShiftId { get; set; }
}

/// <summary>A receipt or payment voucher, each kind with its own numbers. Server only.</summary>
public class Voucher : ICancellable, IRequested
{
    public Guid? RequestId { get; set; }

    public const int PartyMaxLength = 200;
    public const int ReasonMaxLength = 300;

    public int Id { get; set; }

    public VoucherKind Kind { get; set; }

    public long Number { get; set; }

    public VoucherPurpose Purpose { get; set; }

    public DateOnly Date { get; set; }

    public DateTime At { get; set; }

    public int CashBoxId { get; set; }

    public Currency Currency { get; set; }

    public decimal Amount { get; set; }

    public decimal? ExchangeRate { get; set; }

    public string PartyName { get; set; } = "";

    public string? Reason { get; set; }

    public int? SupplierId { get; set; }

    public int? BillId { get; set; }

    public int? StaffId { get; set; }

    public int? PersonId { get; set; }

    public long? SaleId { get; set; }

    public long? ExpenseId { get; set; }

    /// <summary>The currency of the debt it settles, and what it took off it.</summary>
    public Currency? SettledCurrency { get; set; }

    public decimal? SettledAmount { get; set; }

    public int CreatedById { get; set; }

    public DateTime? CancelledAt { get; set; }

    public int? CancelledById { get; set; }

    public string? CancelReason { get; set; }
}

/// <summary>A month the manager closed (and maybe opened again). No row: open. Server only.</summary>
public class MonthClose
{
    public const int NoteMaxLength = 300;

    public int Id { get; set; }

    public int Year { get; set; }

    public int Month { get; set; }

    public bool IsClosed { get; set; }

    public DateTime ClosedAt { get; set; }

    public int ClosedById { get; set; }

    public string? Note { get; set; }

    public DateTime? ReopenedAt { get; set; }

    public int? ReopenedById { get; set; }
}
