using Gym.Domain;
using Gym.UI;

namespace Gym.Admin.Pages;

/// <summary>The texts of the accounting reports and statements (A1).</summary>
public static class AccountingText
{
    public static LocalText BoxStatementTitle { get; } = new("Box statement: {0}", "كشف الصندوق: {0}");

    public static LocalText SupplierStatementTitle { get; } = new("Supplier statement: {0}", "كشف حساب المورّد: {0}");

    public static LocalText DebtorStatementTitle { get; } = new("Account statement: {0}", "كشف حساب: {0}");

    public static LocalText PayablesTitle { get; } = new("What we owe the suppliers", "ما علينا للمورّدين");

    public static LocalText ReceivablesTitle { get; } = new("What others owe us", "ما لنا عند الآخرين");

    public static LocalText PurchasesTitle { get; } = new("Purchases report", "تقرير المشتريات");

    public static LocalText StockTitle { get; } = new("Stock per warehouse", "المخزون حسب المستودع");

    public static LocalText SectionProfitTitle { get; } = new("Section income and costs", "دخل ومصروف الأقسام");

    public static LocalText Movements { get; } = new("Movements", "الحركات");

    public static LocalText BalancesTable { get; } = new("Balances", "الأرصدة");

    public static LocalText StockTable { get; } = new("Items", "الأصناف");

    public static LocalText BySupplier { get; } = new("By supplier", "حسب المورّد");

    public static LocalText BySection { get; } = new("By section", "حسب القسم");

    public static LocalText Opening { get; } = new("Opening balance", "الرصيد الافتتاحي");

    public static LocalText In { get; } = new("In", "الداخل");

    public static LocalText Out { get; } = new("Out", "الخارج");

    public static LocalText Closing { get; } = new("Closing balance", "الرصيد الختامي");

    public static LocalText Usd { get; } = new("USD", "دولار");

    public static LocalText Syp { get; } = new("SYP", "ليرة");

    /// <summary>0 = what, 1 = the currency.</summary>
    public static LocalText PerCurrency { get; } = new("{0} ({1})", "{0} ({1})");

    public static LocalText InUsd { get; } = new("In (USD)", "داخل (دولار)");

    public static LocalText OutUsd { get; } = new("Out (USD)", "خارج (دولار)");

    public static LocalText InSyp { get; } = new("In (SYP)", "داخل (ليرة)");

    public static LocalText OutSyp { get; } = new("Out (SYP)", "خارج (ليرة)");

    public static LocalText ColumnType { get; } = new("Type", "النوع");

    public static LocalText ColumnNumber { get; } = new("No.", "الرقم");

    public static LocalText ColumnNote { get; } = new("Note", "ملاحظة");

    public static LocalText ColumnBalance { get; } = new("Balance", "الرصيد");

    public static LocalText ColumnSupplier { get; } = new("Supplier", "المورّد");

    public static LocalText ColumnName { get; } = new("Name", "الاسم");

    public static LocalText ColumnPhone { get; } = new("Phone", "الهاتف");

    public static LocalText ColumnSection { get; } = new("Section", "القسم");

    public static LocalText ColumnUnit { get; } = new("Unit", "الوحدة");

    public static LocalText ColumnUnitCost { get; } = new("Unit cost", "كلفة الوحدة");

    public static LocalText ColumnValue { get; } = new("Value", "القيمة");

    public static LocalText Bills { get; } = new("Bills", "عدد الفواتير");

    public static LocalText NoSection { get; } = new("No section", "بلا قسم");

    public static LocalText StockValue { get; } = new("Value of the goods in stock", "قيمة البضاعة في المخزون");

    public static LocalText StockValueNote { get; } = new("Goods in stock now (not in the net)", "البضاعة في المخزون الآن (خارج الصافي)");

    public static LocalText WithdrawalsNote { get; } = new("Management's own withdrawals (not in the net)", "سحوبات خاصة للإدارة (خارج الصافي)");

    public static LocalText UnassignedPurchases { get; } = new("Of which bought for no section", "منها مشتريات بلا قسم");

    public static LocalText RawMaterialsNote { get; } = new(
        "\"Raw materials\" expenses (do not enter the same goods as a bill too)", "مصاريف «مواد أولية» (لا تُدخل البضاعة نفسها كفاتورة أيضًا)");

    public static LocalText Salaries { get; } = new("Salaries", "الرواتب");

    public static LocalText WholeGym { get; } = new("Whole gym", "النادي كاملًا");

    /// <summary>0 = the movement's kind: the row that cancels another one.</summary>
    public static LocalText Cancelled { get; } = new("Cancelled: {0}", "إلغاء: {0}");

    public static LocalText MovementOpening { get; } = new("Opening balance", "رصيد افتتاحي");

    public static LocalText MovementSale { get; } = new("Sale", "بيع");

    public static LocalText MovementSubscription { get; } = new("Subscription", "اشتراك");

    public static LocalText MovementPrivateTraining { get; } = new("Private training", "تدريب خاص");

    public static LocalText MovementReceipt { get; } = new("Receipt voucher", "سند قبض");

    public static LocalText MovementPayment { get; } = new("Payment voucher", "سند دفع");

    public static LocalText MovementTransferOut { get; } = new("Transfer out", "تحويل صادر");

    public static LocalText MovementTransferIn { get; } = new("Transfer in", "تحويل وارد");

    public static LocalText MovementExpense { get; } = new("Expense", "مصروف");

    public static LocalText MovementPayroll { get; } = new("Payroll", "رواتب");

    public static LocalText MovementSupplier { get; } = new("Supplier payment", "دفعة لمورّد");

    public static LocalText MovementRefund { get; } = new("Refund", "استرداد");

    public static LocalText MovementCount { get; } = new("Count difference", "فرق جرد");

    public static LocalText EntryBill { get; } = new("Purchase bill", "فاتورة شراء");

    public static LocalText EntryReturn { get; } = new("Purchase return", "مرتجع شراء");

    public static LocalText EntryPayment { get; } = new("Payment", "دفعة");

    public static LocalText EntrySale { get; } = new("Sale on account", "بيع على الحساب");

    public static LocalText EntryAdvance { get; } = new("Advance", "سلفة");

    /// <summary>More was deducted than the salary: owed, and taken by the next payroll.</summary>
    public static LocalText EntryPayrollCarried { get; } = new("Carried over from the salary", "مُرحَّل من الراتب");

    public static LocalText EntryPayroll { get; } = new("Deducted from the salary", "خصم من الراتب");

    public static LocalText UnitPiece { get; } = new("Piece", "قطعة");

    public static LocalText UnitKilogram { get; } = new("kg", "كغ");

    public static LocalText UnitGram { get; } = new("g", "غ");

    public static LocalText UnitLitre { get; } = new("Litre", "ليتر");

    public static LocalText UnitMillilitre { get; } = new("ml", "مل");

    public static LocalText Movement(CashMovementType type) => type switch
    {
        CashMovementType.OpeningBalance => MovementOpening,
        CashMovementType.Sale => MovementSale,
        CashMovementType.Subscription => MovementSubscription,
        CashMovementType.PrivateTraining => MovementPrivateTraining,
        CashMovementType.ReceiptVoucher => MovementReceipt,
        CashMovementType.PaymentVoucher => MovementPayment,
        CashMovementType.TransferOut => MovementTransferOut,
        CashMovementType.TransferIn => MovementTransferIn,
        CashMovementType.Expense => MovementExpense,
        CashMovementType.Payroll => MovementPayroll,
        CashMovementType.SupplierPayment => MovementSupplier,
        CashMovementType.Refund => MovementRefund,
        _ => MovementCount,
    };

    public static LocalText Entry(AccountEntryKind kind) => kind switch
    {
        AccountEntryKind.OpeningBalance => MovementOpening,
        AccountEntryKind.PurchaseBill => EntryBill,
        AccountEntryKind.PurchaseReturn => EntryReturn,
        AccountEntryKind.Payment => EntryPayment,
        AccountEntryKind.Refund => MovementRefund,
        AccountEntryKind.SaleOnAccount => EntrySale,
        AccountEntryKind.Advance => EntryAdvance,
        AccountEntryKind.PayrollCarriedOver => EntryPayrollCarried,
        _ => EntryPayroll,
    };

    public static LocalText Unit(ProductUnit unit) => unit switch
    {
        ProductUnit.Kilogram => UnitKilogram,
        ProductUnit.Gram => UnitGram,
        ProductUnit.Litre => UnitLitre,
        ProductUnit.Millilitre => UnitMillilitre,
        _ => UnitPiece,
    };
}
