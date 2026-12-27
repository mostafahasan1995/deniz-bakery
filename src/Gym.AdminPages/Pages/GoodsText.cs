using Gym.UI;

namespace Gym.Admin.Pages;

/// <summary>The table of items inside a bill or a stock document.</summary>
public static class GoodsText
{
    public static LocalText AddItem { get; } = new("Add items: name or barcode", "أضف أصنافًا: الاسم أو الباركود");

    public static LocalText Item { get; } = new("Item", "الصنف");

    public static LocalText Quantity { get; } = new("Quantity", "الكمية");

    public static LocalText UnitCost { get; } = new("Unit price", "سعر الوحدة");

    public static LocalText Total { get; } = new("Total", "المجموع");

    public static LocalText Remove { get; } = new("Remove the line", "حذف السطر");

    /// <summary>0 = the quantity with its unit.</summary>
    public static LocalText InStock { get; } = new("In stock: {0}", "الموجود: {0}");

    /// <summary>0 = the quantity with its unit.</summary>
    public static LocalText Bought { get; } = new("Bought: {0}", "المشترى: {0}");

    public static LocalText NoLines { get; } = new("No items yet. Search above and press an item.", "لا أصناف بعد. ابحث أعلاه واضغط على الصنف.");

    public static LocalText NoMatch { get; } = new("No item with this name.", "لا يوجد صنف بهذا الاسم.");
}

/// <summary>Purchase bills and returns.</summary>
public static class PurchasesText
{
    public static LocalText NewBill { get; } = new("New bill", "فاتورة جديدة");

    public static LocalText NewReturn { get; } = new("Return goods", "مرتجع");

    public static LocalText NewBillTitle { get; } = new("New purchase bill", "فاتورة شراء جديدة");

    public static LocalText NewReturnTitle { get; } = new("Goods returned to a supplier", "بضاعة مرتجعة إلى مورّد");

    /// <summary>0 = the bill's number.</summary>
    public static LocalText ReturnOf { get; } = new("Return from bill no. {0}", "مرتجع من الفاتورة رقم {0}");

    public static LocalText ReturnMessage { get; } = new("Type what goes back. The rest of the bill stays.", "اكتب الكمية المرتجعة فقط، وتبقى بقية الفاتورة كما هي.");

    public static LocalText AllSuppliers { get; } = new("All suppliers", "كل المورّدين");

    public static LocalText UnpaidOnly { get; } = new("Not fully paid (any date)", "غير المسدّدة (كل التواريخ)");

    public static LocalText ColumnBill { get; } = new("Bill", "الفاتورة");

    public static LocalText ColumnPlace { get; } = new("Warehouse", "المستودع");

    public static LocalText ColumnState { get; } = new("Payment", "التسديد");

    public static LocalText BillNumber { get; } = new("Bill no. {0}", "فاتورة رقم {0}");

    public static LocalText ReturnNumber { get; } = new("Return no. {0}", "مرتجع رقم {0}");

    public static LocalText SupplierNo { get; } = new("Supplier's no. {0}", "رقم المورّد {0}");

    public static LocalText SupplierBillNo { get; } = new("Number on the supplier's bill", "رقم فاتورة المورّد");

    public static LocalText Paid { get; } = new("Paid", "مسدّدة");

    public static LocalText Unpaid { get; } = new("Not paid", "غير مسدّدة");

    public static LocalText PartPaid { get; } = new("Part paid", "مسدّدة جزئيًا");

    public static LocalText Returned { get; } = new("Return", "مرتجع");

    /// <summary>0 = what is left to pay.</summary>
    public static LocalText Left { get; } = new("Left: {0}", "الباقي: {0}");

    /// <summary>0 = the amounts.</summary>
    public static LocalText TotalBills { get; } = new("Bills minus returns: {0}", "الفواتير ناقص المرتجعات: {0}");

    public static LocalText TotalLeft { get; } = new("Left to pay: {0}", "الباقي للدفع: {0}");

    public static LocalText Empty { get; } = new("No bills in this period.", "لا توجد فواتير في هذه الفترة.");

    public static LocalText Report { get; } = new("Purchases report", "تقرير المشتريات");

    public static LocalText IntoWarehouse { get; } = new("Into warehouse", "إلى مستودع");

    public static LocalText OutOfWarehouse { get; } = new("From warehouse", "من مستودع");

    public static LocalText BillCurrency { get; } = new("Currency of the bill", "عملة الفاتورة");

    public static LocalText Discount { get; } = new("Discount on the bill", "حسم على الفاتورة");

    public static LocalText DiscountTooBig { get; } = new("The discount is more than the bill.", "الحسم أكبر من قيمة الفاتورة.");

    /// <summary>0 = the total.</summary>
    public static LocalText TotalIs { get; } = new("Total: {0}", "المجموع: {0}");

    public static LocalText PaymentLabel { get; } = new("Payment", "الدفع");

    public static LocalText PayLater { get; } = new("Pay later", "الدفع لاحقًا");

    public static LocalText PayNow { get; } = new("Pay now", "الدفع الآن");

    public static LocalText PaidNow { get; } = new("Paid now (all or a part)", "المدفوع الآن (كامل أو جزء)");

    public static LocalText SaveBill { get; } = new("Save the bill", "حفظ الفاتورة");

    public static LocalText SaveReturn { get; } = new("Save the return", "حفظ المرتجع");

    public static LocalText BillSaved { get; } = new("Bill no. {0} saved.", "تم حفظ الفاتورة رقم {0}.");

    public static LocalText ReturnSaved { get; } = new("Return no. {0} saved.", "تم حفظ المرتجع رقم {0}.");

    public static LocalText PayBill { get; } = new("Pay", "دفع");

    public static LocalText CancelBill { get; } = new("Cancel the bill", "إلغاء الفاتورة");

    public static LocalText CancelReturn { get; } = new("Cancel the return", "إلغاء المرتجع");

    public static LocalText CancelBillTitle { get; } = new("Cancel bill no. {0}?", "إلغاء الفاتورة رقم {0}؟");

    public static LocalText CancelReturnTitle { get; } = new("Cancel return no. {0}?", "إلغاء المرتجع رقم {0}؟");

    // The bill on paper

    public static LocalText SlipSupplier { get; } = new("Supplier", "المورّد");

    public static LocalText SlipSubtotal { get; } = new("Items", "الأصناف");

    public static LocalText SlipDiscount { get; } = new("Discount", "الحسم");

    /// <summary>0 = the voucher's number, 1 = the day.</summary>
    public static LocalText SlipPayment { get; } = new("Paid, voucher no. {0}, {1}", "دفعة، سند رقم {0}، {1}");

    public static LocalText SlipReturned { get; } = new("Goods returned", "بضاعة مرتجعة");

    public static LocalText SlipLeft { get; } = new("Left to pay", "الباقي للدفع");
}

/// <summary>Warehouses: stock per warehouse, transfers, goods used and thrown away.</summary>
public static class WarehousesText
{
    public static LocalText TabStock { get; } = new("Stock", "المخزون");

    public static LocalText TabDocuments { get; } = new("Movements", "الحركات");

    public static LocalText Transfer { get; } = new("Transfer goods", "نقل بضاعة");

    public static LocalText Issue { get; } = new("Goods used", "إخراج");

    public static LocalText Waste { get; } = new("Damaged", "تالف");

    public static LocalText TransferTitle { get; } = new("Goods from one warehouse to another", "نقل بضاعة بين المستودعات");

    public static LocalText IssueTitle { get; } = new("Goods used (coffee, kitchen…)", "بضاعة مستهلكة (قهوة، مطبخ…)");

    public static LocalText WasteTitle { get; } = new("Damaged or expired goods", "بضاعة تالفة أو منتهية الصلاحية");

    public static LocalText GivenBy { get; } = new("Given by", "المسلِّم");

    public static LocalText ReceivedBy { get; } = new("Received by", "المستلِم");

    public static LocalText NotWritten { get; } = new("Not written", "غير محدد");

    public static LocalText LowOnly { get; } = new("Low stock only", "المنخفض فقط");

    /// <summary>0 = the value.</summary>
    public static LocalText StockValue { get; } = new("Value of the goods: {0}", "قيمة البضاعة: {0}");

    public static LocalText StockValueHint { get; } = new("Items without a known cost are not counted in it.", "الأصناف التي لا تُعرف كلفتها غير محسوبة.");

    public static LocalText ColumnDocument { get; } = new("Movement", "الحركة");

    public static LocalText ColumnWay { get; } = new("From / to", "من / إلى");

    public static LocalText ColumnItems { get; } = new("Items", "الأصناف");

    /// <summary>0 = from, 1 = to.</summary>
    public static LocalText Way { get; } = new("From {0} to {1}", "من {0} إلى {1}");

    public static LocalText TransferNumber { get; } = new("Goods transfer no. {0}", "نقل بضاعة رقم {0}");

    public static LocalText IssueNumber { get; } = new("Goods used no. {0}", "إخراج بضاعة رقم {0}");

    public static LocalText WasteNumber { get; } = new("Damaged goods no. {0}", "بضاعة تالفة رقم {0}");

    public static LocalText Saved { get; } = new("Saved: {0}.", "تم الحفظ: {0}.");

    public static LocalText CancelDocument { get; } = new("Cancel it", "إلغاء الحركة");

    public static LocalText CancelTitle { get; } = new("Cancel {0}?", "إلغاء {0}؟");

    public static LocalText EmptyDocuments { get; } = new("No movements in this period.", "لا توجد حركات في هذه الفترة.");

    /// <summary>The goods movement report (A2).</summary>
    public static LocalText TabMovement { get; } = new("In and out", "حركة المواد");

    public static LocalText MovementTitle { get; } = new("Goods movement: {0}", "حركة المواد: {0}");

    public static LocalText AllItems { get; } = new("All items", "كل الأصناف");

    public static LocalText RawOnly { get; } = new("Raw materials", "المواد الأولية");

    public static LocalText ForSaleOnly { get; } = new("Items for sale", "أصناف البيع");

    public static LocalText ByQuantity { get; } = new("Quantity", "الكمية");

    public static LocalText ByValue { get; } = new("Value", "القيمة");

    public static LocalText Warehouse { get; } = new("Warehouse", "المستودع");

    public static LocalText Opening { get; } = new("At start", "أول المدة");

    /// <summary>Also goods entered without a bill.</summary>
    public static LocalText Bought { get; } = new("Bought, entered", "شراء وإدخال");

    public static LocalText Received { get; } = new("From others", "وارد من مستودع");

    public static LocalText BroughtBack { get; } = new("Brought back", "مرتجع بيع");

    public static LocalText Sold { get; } = new("Sold", "مبيع");

    public static LocalText Used { get; } = new("Used, damaged", "إخراج وتالف");

    public static LocalText Issued { get; } = new("Used", "إخراج");

    public static LocalText ToSupplier { get; } = new("To supplier", "مرتجع شراء");

    public static LocalText Sent { get; } = new("To others", "صادر لمستودع");

    public static LocalText Counted { get; } = new("Count diff.", "فرق جرد");

    public static LocalText Closing { get; } = new("At end", "آخر المدة");

    public static LocalText Consumed { get; } = new("Consumed", "المستهلك");

    public static LocalText ReceivedFrom { get; } = new("Came from", "ورد من");

    /// <summary>0 = the value of what was used up, 1 = the value of what is left.</summary>
    public static LocalText MovementTotals { get; } = new("Consumed: {0} · Left at the end: {1}", "المستهلك: {0} · الباقي آخر المدة: {1}");

    public static LocalText ConsumedHint { get; } = new(
        "Consumed = sold (less what came back) + used + damaged + missing at the count. By the day the goods were entered.",
        "المستهلك = المبيع بعد طرح المرتجع + الإخراج + التالف + نقص الجرد. التاريخ هو يوم إدخال البضاعة.");

    public static LocalText EmptyMovement { get; } = new("No goods here in this period.", "لا توجد مواد هنا في هذه الفترة.");

    public static LocalText EmptyStock { get; } = new("No items here.", "لا توجد أصناف هنا.");
}
