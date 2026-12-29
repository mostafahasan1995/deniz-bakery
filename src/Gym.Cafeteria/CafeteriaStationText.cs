using Gym.Domain;
using Gym.UI;

namespace Gym.Cafeteria;

/// <summary>
/// The Cafeteria strings of H2 stage 2 (docs/PLAN.md "Dynamic staff, lists and network (H2)"): the stock count, the shift
/// closed offline, the payment method at checkout, the actions a login may not use.
/// </summary>
public static class CafeteriaStationText
{
    // On account (A1): the customer pays later

    public static LocalText OnAccount { get; } = new("On account", "على الحساب");

    public static LocalText OnAccountHint { get; } = new("No cash now: write it on someone's account", "بدون نقد الآن: يُسجَّل على حساب شخص");

    public static LocalText OnAccountTitle { get; } = new("On whose account?", "على حساب مَن؟");

    public static LocalText OnAccountSearch { get; } = new("Search a name, or type a new one", "ابحث عن اسم، أو اكتب اسمًا جديدًا");

    public static LocalText StaffMember { get; } = new("Staff", "موظف");

    public static LocalText OtherPerson { get; } = new("Other person", "شخص آخر");

    /// <summary>0 = the name typed.</summary>
    public static LocalText NewPerson { get; } = new("New person: {0}", "شخص جديد: {0}");

    public static LocalText PersonPhone { get; } = new("Phone (optional)", "الهاتف (اختياري)");

    public static LocalText ChooseWho { get; } = new("Choose who takes it.", "اختر الشخص.");

    public static LocalText Trader { get; } = new("Trader", "تاجر");

    public static LocalText WholesalePrices { get; } = new("Wholesale prices", "بأسعار الجملة");

    /// <summary>0 = the amount of the sale.</summary>
    public static LocalText SaleAmount { get; } = new("The sale: {0}", "قيمة البيع: {0}");

    public static LocalText PaysNow { get; } = new("Pays now (if any)", "يدفع الآن (إن وُجد)");

    /// <summary>0 = the part that stays on his account.</summary>
    public static LocalText RestOnAccount { get; } = new("Stays on the account: {0}", "يبقى على الحساب: {0}");

    public static LocalText PaysNowWrong { get; } = new("Write an amount up to the sale's.", "اكتب مبلغًا لا يزيد عن قيمة البيع.");

    /// <summary>On the receipt.</summary>
    public static LocalText PaidAtSale { get; } = new("Paid now", "دفع الآن");

    /// <summary>0 = what he paid at the sale.</summary>
    public static LocalText PaidNowIs { get; } = new("Paid now: {0}", "دفع الآن: {0}");

    public static LocalText ChangePrice { get; } = new("Change the price", "تغيير السعر");

    public static LocalText NewPrice { get; } = new("Price of one in this sale", "سعر الواحد في هذا البيع");

    public static LocalText OwnPrice { get; } = new("Empty: the usual price", "فارغ: السعر المعتاد");

    public static LocalText PriceChanged { get; } = new("changed", "معدَّل");

    public static LocalText WriteOnAccount { get; } = new("Write on the account", "تسجيل على الحساب");

    public static LocalText OnAccountOf { get; } = new("On the account of", "على حساب");

    /// <summary>0 = the receipt's number, 1 = the name, 2 = the time.</summary>
    public static LocalText SaleDetailOnAccount { get; } = new("{0} · on account: {1} · {2}", "{0} · على حساب {1} · {2}");

    /// <summary>0 = the amount.</summary>
    public static LocalText SoldOnAccount { get; } = new("On account (not in the box): {0}", "على الحساب (ليس في الصندوق): {0}");

    public static LocalText ReportHandedTo { get; } = new("Handed to", "سُلِّم إلى");

    public static LocalText EnterDecimal { get; } = new("Enter a number, e.g. 2.5 (up to 3 decimals).", "أدخل رقمًا، مثل 2.5 (حتى 3 خانات عشرية).");

    public static LocalText Warehouse { get; } = new("Warehouse", "المستودع");

    // Stock count

    public static LocalText StockCount { get; } = new("Stock count", "جرد المخزون");

    public static LocalText CurrentCount { get; } = new("Current count", "الجرد الحالي");

    public static LocalText PastCounts { get; } = new("Past counts", "عمليات الجرد السابقة");

    public static LocalText StartTitle { get; } = new("Start a stock count", "بدء جرد للمخزون");

    public static LocalText StartText { get; } = new(
        "The system's quantities are kept as they are now; then enter what you count, item by item. Sales go on meanwhile and still count.",
        "تُحفظ كميات النظام كما هي الآن، ثم أدخل ما تعدّه صنفًا صنفًا. يستمر البيع خلال الجرد ويُحتسب.");

    public static LocalText StartCount { get; } = new("Start count", "بدء الجرد");

    public static LocalText NoteOptional { get; } = new("Note (optional)", "ملاحظة (اختيارية)");

    public static LocalText NeedsServer { get; } = new(
        "Counting needs the server: start it when this PC is online. Selling goes on offline.",
        "يحتاج الجرد إلى الخادم: ابدأه عندما يكون هذا الجهاز متصلًا. البيع مستمر دون اتصال.");

    public static LocalText OfflineTitle { get; } = new("The server is not reachable", "الخادم غير متاح");

    public static LocalText StartedBy { get; } = new("Started {0} by {1}", "بدأ {0} بواسطة {1}");

    public static LocalText CountedOf { get; } = new("Counted {0} of {1}", "تم عدّ {0} من {1}");

    public static LocalText FilterAll { get; } = new("All", "الكل");

    public static LocalText FilterNotCounted { get; } = new("Not counted", "غير معدود");

    public static LocalText FilterDifferences { get; } = new("Differences", "الفروقات");

    public static LocalText ColumnSystem { get; } = new("System", "النظام");

    public static LocalText ColumnCounted { get; } = new("Counted", "المعدود");

    public static LocalText ColumnDifference { get; } = new("Difference", "الفرق");

    public static LocalText ColumnValue { get; } = new("Value", "القيمة");

    public static LocalText CountThisItem { get; } = new("Count this item", "عدّ هذا الصنف");

    public static LocalText InSystem { get; } = new("In the system: {0}", "في النظام: {0}");

    public static LocalText SaveNext { get; } = new("Save and next", "حفظ والتالي");

    public static LocalText MarkNotCounted { get; } = new("Mark as not counted", "تعليمه كغير معدود");

    public static LocalText ScanOrSearch { get; } = new("Scan a barcode or search", "امسح الباركود أو ابحث");

    public static LocalText ApplyCount { get; } = new("Apply count", "تطبيق الجرد");

    public static LocalText CancelCount { get; } = new("Cancel count", "إلغاء الجرد");

    public static LocalText ApplyTitle { get; } = new("Apply the count?", "تطبيق الجرد؟");

    public static LocalText ApplyText { get; } = new(
        "The differences become stock movements of the kind \"count adjustment\" with this note. Items not counted keep their stock.",
        "تتحول الفروقات إلى حركات مخزون من نوع «تسوية جرد» مع هذه الملاحظة. تبقى الأصناف غير المعدودة كما هي.");

    public static LocalText ApplySummary { get; } = new("Counted: {0} · with a difference: {1}", "المعدود: {0} · فيها فرق: {1}");

    public static LocalText ApplyNoteHint { get; } = new("e.g. Monthly count", "مثال: الجرد الشهري");

    public static LocalText Applied { get; } = new("The count was applied.", "تم تطبيق الجرد.");

    public static LocalText CancelTitle { get; } = new("Cancel this count?", "إلغاء هذا الجرد؟");

    public static LocalText CancelText { get; } = new(
        "The counted quantities are dropped and the stock stays as it is.",
        "تُحذف الكميات المعدودة ويبقى المخزون كما هو.");

    public static LocalText Cancelled { get; } = new("The count was cancelled.", "تم إلغاء الجرد.");

    public static LocalText StatusOpen { get; } = new("Open", "مفتوح");

    public static LocalText StatusApplied { get; } = new("Applied", "مطبّق");

    public static LocalText StatusCancelled { get; } = new("Cancelled", "ملغى");

    public static LocalText TotalDifference { get; } = new("Total difference", "إجمالي الفرق");

    public static LocalText NoCounts { get; } = new("No counts yet", "لا توجد عمليات جرد بعد");

    public static LocalText NoCountsText { get; } = new(
        "Start a count to compare the shelves with the system.",
        "ابدأ جردًا لمقارنة الرفوف مع النظام.");

    public static LocalText PickLine { get; } = new("Choose an item in the list or scan it.", "اختر صنفًا من القائمة أو امسحه.");

    public static LocalText AllCounted { get; } = new("Every item is counted. Apply the count when you are done.", "تم عدّ جميع الأصناف. طبّق الجرد عند الانتهاء.");

    public static LocalText HistoryLine { get; } = new("Counted: {0} · differences: {1}", "المعدود: {0} · الفروقات: {1}");

    public static LocalText MovementCount { get; } = new("Count adjustment", "تسوية جرد");

    public static LocalText ScanNotInCount { get; } = new("This barcode is not in the count.", "هذا الباركود غير موجود في الجرد.");

    // The shift closed offline (H2: the close goes through the outbox)

    public static LocalText ClosedOfflineSynced { get; } = new("Closed offline at {0} · synced at {1}", "أُغلقت دون اتصال الساعة {0} · وصلت للخادم {1}");

    public static LocalText ClosedOfflineWaiting { get; } = new("Closed offline at {0} · waiting to sync", "أُغلقت دون اتصال الساعة {0} · بانتظار المزامنة");

    public static LocalText ReportClosedOffline { get; } = new("Closed offline", "أُغلقت دون اتصال");

    public static LocalText ReportSyncedAt { get; } = new("Synced {0}", "وصلت للخادم {0}");

    public static LocalText ReportWaitingSync { get; } = new("Waiting to sync", "بانتظار المزامنة");

    // Checkout and permissions

    public static LocalText PaidBy { get; } = new("Paid by {0}: no cash to count.", "الدفع عبر {0}: لا نقد للعدّ.");

    public static LocalText TotalBy { get; } = new("Total · {0}", "المجموع · {0}");

    public static LocalText SaleDetailMethod { get; } = new("Receipt {0} · {1} · {2}", "إيصال رقم {0} · {1} · {2}");

    public static LocalText ActionNotAllowed { get; } = new(
        "Your permissions do not allow this. The manager can change them in the Admin app.",
        "صلاحياتك لا تسمح بذلك. يمكن للمدير تغييرها من تطبيق الإدارة.");

    // Deniz: the ways of selling, prices that are not set, goods above the recorded stock.

    public static LocalText NoPrice { get; } = new("Price not set", "السعر غير محدد");

    /// <summary>0 = the item.</summary>
    public static LocalText NoPriceYet { get; } = new("{0} has no price yet. Ask the manager to set it.", "لم يُحدَّد سعر {0} بعد. اطلب من المدير تحديده.");

    public static LocalText PrintIfAsked { get; } = new("Not printed. Print it if the customer asks.", "لم تُطبع. اطبعها إذا طلبها الزبون.");

    // The quick choice of a way of selling

    public static LocalText HowMuch { get; } = new("Which one?", "أي نوع؟");

    public static LocalText AddToOrder { get; } = new("Add", "إضافة");

    public static LocalText TypeWeight { get; } = new("Weight on the scale", "الوزن على الميزان");

    public static LocalText Grams { get; } = new("Grams", "غرام");

    public static LocalText Kilos { get; } = new("Kilos", "كيلو");

    public static LocalText WeightWrong { get; } = new("Type the weight, for example 750", "اكتب الوزن، مثلًا 750");

    public static LocalText OrderedAs { get; } = new("What is it? (people, filling, colour)", "ما هو؟ (عدد الأشخاص، الحشوة، اللون)");

    public static LocalText AgreedPrice { get; } = new("Price", "السعر");

    public static LocalText PriceWrong { get; } = new("Type the price", "اكتب السعر");

    public static LocalText Erase { get; } = new("Erase the last digit", "مسح آخر رقم");

    /// <summary>In front of the lowest price.</summary>
    public static LocalText From { get; } = new("from", "ابتداءً من");

    /// <summary>0 = the unit.</summary>
    public static LocalText PerUnit { get; } = new("per {0}", "لكل {0}");

    /// <summary>0 = how much was sold above the recorded stock.</summary>
    public static LocalText UnrecordedMark { get; } = new("Not recorded: {0}", "غير مسجل: {0}");

    public static LocalText UnrecordedShort { get; } = new("Not recorded", "غير مسجل");

    /// <summary>0 = how much is missing.</summary>
    public static LocalText NotEnteredYet { get; } = new("Not entered yet: {0}", "غير مسجل بعد: {0}");

    public static LocalText NotEnteredHint { get; } = new("Please correct the quantities or do a stock count.", "يرجى تصحيح الكميات أو إجراء جرد.");

    public static LocalText NoQuantityYet { get; } = new("No quantity entered yet", "لم تُدخل كمية بعد");

    /// <summary>"Not recorded: 2", "Not recorded: 0.5 kg".</summary>
    public static string Unrecorded(decimal quantity, ProductUnit unit, AppLanguage language) => UnrecordedMark.Format(language, Quantity(quantity, unit, language));

    /// <summary>"2", or with the unit when the item is not counted by the piece.</summary>
    public static string Quantity(decimal quantity, ProductUnit unit, AppLanguage language) =>
        unit == ProductUnit.Piece ? NumberText.Format(quantity) : BidiText.FixNumbers(UnitNames.Quantity(quantity, unit, language == AppLanguage.Arabic), language);
}
