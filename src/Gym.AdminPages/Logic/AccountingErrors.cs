using Gym.Admin.Pages;
using Gym.UI;

namespace Gym.Admin.Logic;

/// <summary>The messages for the server's accounting error codes (A1). Every Admin page shows them (<see cref="AdminErrors"/>).</summary>
public static class AccountingErrors
{
    public static LocalText MonthClosed { get; } = new(
        "This month is closed. Use a day of an open month, or open the month again (Accounting > Month close).",
        "هذا الشهر مقفل. اختر يومًا من شهر مفتوح، أو أعد فتح الشهر (المحاسبة ← إقفال الشهر).");

    public static LocalText MonthStateChanged { get; } = new("The month was already changed. The list is loaded again.", "تغيّرت حالة الشهر مسبقًا. أُعيد تحميل القائمة.");

    public static LocalText AlreadyCancelled { get; } = new("It was already cancelled.", "تم إلغاؤه مسبقًا.");

    public static LocalText SameBox { get; } = new("Choose two different boxes.", "اختر صندوقين مختلفين.");

    public static LocalText SameWarehouse { get; } = new("Choose two different warehouses.", "اختر مستودعين مختلفين.");

    public static LocalText SupplierRequired { get; } = new("Choose the supplier.", "اختر المورّد.");

    public static LocalText StaffRequired { get; } = new("Choose the staff member.", "اختر الموظف.");

    public static LocalText DebtorRequired { get; } = new("Choose who it is for.", "اختر الشخص.");

    public static LocalText CategoryRequired { get; } = new("Choose the expense category.", "اختر فئة المصروف.");

    public static LocalText EmptyBill { get; } = new("Add at least one item to the bill.", "أضف صنفًا واحدًا على الأقل إلى الفاتورة.");

    public static LocalText EmptyDocument { get; } = new("Add at least one item.", "أضف صنفًا واحدًا على الأقل.");

    public static LocalText InvalidQuantity { get; } = new("Enter a quantity above 0 (up to 3 decimals).", "أدخل كمية أكبر من 0 (حتى 3 أرقام عشرية).");

    public static LocalText InvalidRefund { get; } = new(
        "Choose at least one item, and no more than was sold and not refunded yet.", "اختر صنفًا واحدًا على الأقل، وبكمية لا تزيد عمّا بيع ولم يُسترد بعد.");

    public static LocalText ExpenseFromVoucher { get; } = new(
        "This expense comes from a payment voucher. Cancel the voucher instead.", "هذا المصروف مسجّل بسند دفع. ألغِ السند بدلًا من ذلك.");

    public static LocalText NotFound { get; } = new("It is no longer there. Open the page again.", "لم يعد موجودًا. افتح الصفحة من جديد.");

    public static LocalText NotOwnBox { get; } = new(
        "You can pay only out of your own box. Open your shift first.", "يمكنك الدفع من صندوقك فقط. افتح ورديتك أولًا.");

    private static readonly Dictionary<string, LocalText> ByCode = new(StringComparer.Ordinal)
    {
        ["month_closed"] = MonthClosed,
        ["month_already_closed"] = MonthStateChanged,
        ["month_not_closed"] = MonthStateChanged,
        ["already_cancelled"] = AlreadyCancelled,
        ["same_cash_box"] = SameBox,
        ["not_own_box"] = NotOwnBox,
        ["same_warehouse"] = SameWarehouse,
        ["supplier_required"] = SupplierRequired,
        ["staff_required"] = StaffRequired,
        ["debtor_required"] = DebtorRequired,
        ["expense_category_required"] = CategoryRequired,
        ["empty_bill"] = EmptyBill,
        ["empty_document"] = EmptyDocument,
        ["invalid_quantity"] = InvalidQuantity,
        ["invalid_refund"] = InvalidRefund,
        ["expense_from_voucher"] = ExpenseFromVoucher,
        ["section_not_found"] = NotFound,
        ["cash_box_not_found"] = NotFound,
        ["cash_transfer_not_found"] = NotFound,
        ["warehouse_not_found"] = NotFound,
        ["supplier_not_found"] = NotFound,
        ["purchase_not_found"] = NotFound,
        ["person_not_found"] = NotFound,
        ["voucher_not_found"] = NotFound,
        ["sale_not_found"] = NotFound,
        ["subscription_not_found"] = NotFound,
        ["stock_document_not_found"] = NotFound,
        ["cash_collection_not_found"] = NotFound,
        ["empty_collection"] = CollectionsText.ChooseBox,
    };

    /// <summary>The message for an error code, or null when it is not an accounting one.</summary>
    public static LocalText? ForCode(string? code) => code is not null && ByCode.TryGetValue(code, out var text) ? text : null;
}
