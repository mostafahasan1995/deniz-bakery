using System.Text.Json.Serialization;

namespace Gym.Contracts;

// Accounting (A1, docs/PLAN.md "Accounting (A1)"): sections, cash boxes and their movements, transfers, vouchers,
// month close. Amounts are in the currency really taken or paid; a box holds dollars and pounds separately.

/// <summary>Something to tell the person after a record was saved (it never blocks): a box or an item below zero, or an overpaid debt.</summary>
public sealed record AccountingWarningDto(
    AccountingWarningKind Kind, string NameEn, string NameAr, decimal Value, Currency? Currency = null, int? Id = null);

/// <summary>A saved record with its warnings.</summary>
public sealed record AccountingResult<T>(T Item, IReadOnlyList<AccountingWarningDto> Warnings);

/// <summary>A record that was cancelled: when, by whom and why. It stays in the lists; a reversing movement was added.</summary>
public sealed record CancelledDto(DateTime At, string By, string Reason);

/// <summary>Cancels a record; the reason is required (<c>reason_required</c>).</summary>
public sealed record CancelRequest(string Reason);

/// <summary>A part of the gym with its own money and goods (Reception, Bar, Cafeteria, ...). Its sales take from <see cref="WarehouseId"/>.</summary>
public sealed record SectionDto(int Id, string? Code, string NameEn, string NameAr, int? WarehouseId, int SortOrder, bool IsActive);

public sealed record SaveSectionRequest(string NameEn, string NameAr, int? WarehouseId = null, int SortOrder = 0, bool IsActive = true);

/// <summary>
/// The last count of a box: at the close of a shift, or when the boxes were emptied (A2; then <see cref="Counted"/> is what
/// stayed in it). The next shift's opening cash.
/// </summary>
public sealed record CashBoxCountDto(DateTime At, string By, CurrencyAmounts Counted);

/// <summary>
/// A cash box or bank account with what it holds now (<see cref="Balance"/> = the sum of its movements, per currency),
/// who holds it, its open shift and its last count. <see cref="BalanceHidden"/>: this login may not see what this box
/// holds (<see cref="Balance"/> is zero and <see cref="LastCount"/> null): show nothing instead of 0.
/// </summary>
public sealed record CashBoxDto(
    int Id,
    string? Code,
    string NameEn,
    string NameAr,
    CashBoxKind Kind,
    int? SectionId,
    int? HolderId,
    string? HolderName,
    bool IsActive,
    CurrencyAmounts Balance,
    int? OpenShiftId = null,
    string? OpenShiftStaff = null,
    CashBoxCountDto? LastCount = null,
    bool BalanceHidden = false);

public sealed record SaveCashBoxRequest(
    string NameEn, string NameAr, CashBoxKind Kind = CashBoxKind.Cash, int? SectionId = null, int? HolderId = null, bool IsActive = true);

/// <summary>What the box had before the first recorded movement. Set again, the old opening balance is reversed.</summary>
public sealed record SetOpeningBalanceRequest(CurrencyAmounts Amount, DateOnly? Date = null, string? Note = null);

/// <summary>
/// The section, box and warehouse of a PC (<c>GET /api/accounting/workplace?sectionId=</c>): what a shift opens on and a
/// sale takes from. A2: the box's balance is what the system expects in it before a shift opens, so the form shows it and
/// the difference while the person types. <see cref="IsProvisional"/>: this PC's own figure (no server now, or work not sent yet).
/// <see cref="IsFirstCount"/>: the box was never counted, so what is counted now is its opening balance and no difference.
/// </summary>
public sealed record WorkplaceDto(SectionDto Section, CashBoxDto CashBox, WarehouseDto? Warehouse, bool IsProvisional = false, bool IsFirstCount = false);

/// <summary>
/// One amount in (+) or out (−) of a box. <see cref="Day"/> is the day it counts on. The links say where it comes from;
/// <see cref="ReversesId"/>: this row cancels that one. <see cref="AdjustsId"/> (on a count difference): that row arrived
/// late from a station with a time before the count, so the counted cash already had it and this row takes it out again.
/// A2: <see cref="Detail"/> says what the amount was for, <see cref="CollectionId"/>: the boxes were emptied
/// (<see cref="CashCollectionDto"/>), <see cref="StaffId"/>: who did it (the filter of the log).
/// </summary>
public sealed record CashMovementDto(
    long Id,
    int CashBoxId,
    DateOnly Day,
    DateTime At,
    CashMovementType Type,
    Currency Currency,
    decimal Amount,
    decimal? ExchangeRate,
    string StaffName,
    string? Note,
    long? Number = null,
    int? ShiftId = null,
    long? SaleId = null,
    int? SubscriptionId = null,
    int? VoucherId = null,
    int? TransferId = null,
    long? ExpenseId = null,
    int? PayrollRunId = null,
    int? RefundId = null,
    long? ReversesId = null,
    long? AdjustsId = null,
    CashMovementDetailDto? Detail = null,
    int? CollectionId = null,
    int? StaffId = null);

/// <summary>A box over local days (both ends included): opening + in − out = closing, per currency, with every movement (oldest first).</summary>
public sealed record CashBoxStatementDto(
    CashBoxDto Box,
    DateOnly From,
    DateOnly To,
    CurrencyAmounts Opening,
    CurrencyAmounts In,
    CurrencyAmounts Out,
    CurrencyAmounts Closing,
    IReadOnlyList<CashMovementDto> Movements,
    IReadOnlyList<CashKindTotalDto>? Kinds = null);

/// <summary>Money moved from one box to another, in one currency (two movements in one transaction).</summary>
public sealed record CashTransferDto(
    int Id,
    long Number,
    DateOnly Date,
    DateTime At,
    int FromBoxId,
    string FromBoxNameEn,
    string FromBoxNameAr,
    int ToBoxId,
    string ToBoxNameEn,
    string ToBoxNameAr,
    Currency Currency,
    decimal Amount,
    string? Note,
    string CreatedBy,
    CancelledDto? Cancelled = null);

/// <summary>
/// A new transfer. <see cref="RequestId"/> (here and on the other new documents: vouchers, bills, returns, stock documents,
/// refunds): an id the app makes once per form; the same id sent again returns the first result instead of a second record.
/// </summary>
public sealed record CreateCashTransferRequest(
    int FromBoxId, int ToBoxId, Currency Currency, decimal Amount, DateOnly? Date = null, string? Note = null, Guid? RequestId = null);

/// <summary>
/// A receipt voucher (سند قبض) or payment voucher (سند دفع), each kind with its own numbers. <see cref="Amount"/> is what
/// moved in the box; <see cref="SettledAmount"/> what it took off the debt, in the debt's currency (converted at
/// <see cref="ExchangeRate"/> when it is another one).
/// </summary>
public sealed record VoucherDto(
    int Id,
    VoucherKind Kind,
    long Number,
    VoucherPurpose Purpose,
    DateOnly Date,
    DateTime At,
    int CashBoxId,
    string CashBoxNameEn,
    string CashBoxNameAr,
    Currency Currency,
    decimal Amount,
    decimal? ExchangeRate,
    string PartyName,
    string? Reason,
    string CreatedBy,
    int? SupplierId = null,
    int? BillId = null,
    long? BillNumber = null,
    int? StaffId = null,
    int? PersonId = null,
    long? SaleId = null,
    long? ExpenseId = null,
    Currency? SettledCurrency = null,
    decimal? SettledAmount = null,
    CancelledDto? Cancelled = null);

/// <summary>
/// A new voucher (the purpose decides receipt or payment). Supplier payment or refund: <see cref="SupplierId"/>, with
/// <see cref="BillId"/> for one bill. Staff advance: <see cref="StaffId"/>. Debt payment: <see cref="StaffId"/> or
/// <see cref="PersonId"/>, with <see cref="SaleId"/> for one sale on account. Expense: <see cref="ExpenseCategoryId"/> and
/// <see cref="SectionId"/> (one record, seen on the Expenses page too). <see cref="SettleCurrency"/>: the currency of the
/// debt it settles (null: the bill's or the sale's, else the voucher's own).
/// </summary>
public sealed record CreateVoucherRequest(
    VoucherPurpose Purpose,
    int CashBoxId,
    Currency Currency,
    decimal Amount,
    DateOnly? Date = null,
    string? PartyName = null,
    string? Reason = null,
    int? SupplierId = null,
    int? BillId = null,
    int? StaffId = null,
    int? PersonId = null,
    long? SaleId = null,
    int? ExpenseCategoryId = null,
    int? SectionId = null,
    Currency? SettleCurrency = null,
    Guid? RequestId = null);

/// <summary>A month the manager closed (and maybe opened again). A month without a row is open.</summary>
public sealed record MonthCloseDto(
    int Year, int Month, bool IsClosed, DateTime ClosedAt, string ClosedBy, string? Note = null, DateTime? ReopenedAt = null, string? ReopenedBy = null);

public sealed record MonthCloseRequest(string? Note = null);

/// <summary>
/// What stays of a section's income = sales − purchases for it − goods from other sections − the salaries of its staff −
/// its expenses, in the report's currency. <see cref="SectionId"/> null: General. <see cref="Refunds"/> are already taken off
/// the revenue lines. <see cref="GoodsMoved"/> (A2): the cost of the goods it received from other sections (+) less what it
/// gave them (−), from the stock transfers; over all sections and General it is 0. <see cref="CashDifferences"/>: what the
/// counts of the section's boxes found more (+) or less (−); a box without a section is General's.
/// </summary>
public sealed record SectionProfitDto(
    int? SectionId,
    string NameEn,
    string NameAr,
    decimal Subscriptions,
    decimal PrivateTraining,
    decimal Sales,
    decimal Purchases,
    decimal Salaries,
    decimal Expenses,
    decimal Refunds = 0,
    decimal GoodsMoved = 0,
    decimal CashDifferences = 0)
{
    public decimal Revenue => Subscriptions + PrivateTraining + Sales;

    public decimal Profit => Revenue - Purchases - GoodsMoved - Salaries - Expenses + CashDifferences;
}

/// <summary>
/// The profit of every section and General (last), over local days. Their sum is the whole gym's profit report.
/// <see cref="UnassignedPurchases"/> (goods bought for no section, e.g. for the main warehouse) are General's purchases:
/// show them on their own line. <see cref="StockValue"/> and <see cref="Withdrawals"/> (what the management took for itself)
/// are for information, not inside the profit.
/// </summary>
public sealed record SectionProfitReportDto(
    DateOnly From, DateOnly To, Currency Currency, IReadOnlyList<SectionProfitDto> Sections, decimal StockValue, decimal RawMaterialsExpenses = 0,
    decimal Withdrawals = 0)
{
    public decimal UnassignedPurchases => Sections.Where(s => s.SectionId is null).Sum(s => s.Purchases);

    public decimal Revenue => Sections.Sum(s => s.Revenue);

    public decimal Purchases => Sections.Sum(s => s.Purchases);

    public decimal Salaries => Sections.Sum(s => s.Salaries);

    public decimal Expenses => Sections.Sum(s => s.Expenses);

    public decimal CashDifferences => Sections.Sum(s => s.CashDifferences);

    public decimal Profit => Sections.Sum(s => s.Profit);
}

/// <summary>One refunded item line: how many, its value (in the refund's currency), and whether the goods were thrown away.</summary>
public sealed record RefundLineDto(int ProductId, string NameEn, string NameAr, int Quantity, decimal Amount, bool Waste, long? LineId = null);

/// <summary>
/// Money given back for a sale or a subscription. <see cref="CashBoxId"/> null and <see cref="OnAccount"/>: the sale was on
/// account, so the debt went down instead. <see cref="EndedOn"/>: the subscription was ended that day.
/// </summary>
public sealed record RefundDto(
    int Id,
    long Number,
    RefundKind Kind,
    DateOnly Date,
    DateTime At,
    Currency Currency,
    decimal Amount,
    decimal? ExchangeRate,
    string Reason,
    string CreatedBy,
    int? CashBoxId = null,
    bool OnAccount = false,
    long? SaleId = null,
    long? SaleNumber = null,
    IReadOnlyList<RefundLineDto>? Lines = null,
    int? SubscriptionId = null,
    Guid? MemberId = null,
    string? MemberName = null,
    DateOnly? EndedOn = null);

/// <summary><see cref="LineId"/>: the line of the sale (<see cref="ReceiptLineDto.LineId"/>); null: the first lines of the item.</summary>
public sealed record RefundSaleLineRequest(int ProductId, int Quantity, bool Waste = false, long? LineId = null);

/// <summary>
/// Refunds a sale: the given lines, or everything not refunded yet when <see cref="Lines"/> is null. The money leaves
/// <see cref="CashBoxId"/> in the currency the customer paid (null: the box it went to).
/// A2, <see cref="AtTill"/>: refunded by the till's employee, so the money leaves the box of the caller's own open shift
/// (<c>no_open_shift</c> without one, <c>not_own_box</c> for another box; a sale on account needs no box). A login with only
/// <c>cafeteria.refund</c> always refunds this way, whatever it sends.
/// </summary>
public sealed record RefundSaleRequest(
    string Reason, IReadOnlyList<RefundSaleLineRequest>? Lines = null, int? CashBoxId = null, bool Waste = false, Guid? RequestId = null, bool AtTill = false);

/// <summary>Refunds a subscription or a private training service: the amount the manager types, and optionally ends it today.</summary>
public sealed record RefundSubscriptionRequest(string Reason, decimal Amount, Currency Currency, int CashBoxId, bool EndNow = false, Guid? RequestId = null);
