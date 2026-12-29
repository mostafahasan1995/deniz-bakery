using Gym.Domain;
using Gym.UI;

namespace Gym.Admin.Pages;

/// <summary>
/// The texts of the accounting screens (A1): short words for a manager who is not an accountant (money in, money out, we
/// owe, they owe us; never debit and credit). The reports' own texts are in <see cref="AccountingText"/>.
/// </summary>
public static class AccountingUiText
{
    // Pages

    public static LocalText CashBoxes { get; } = new("Cash boxes", "الصناديق");

    public static LocalText Vouchers { get; } = new("Vouchers", "سندات القبض والدفع");

    public static LocalText Suppliers { get; } = new("Suppliers", "المورّدون");

    public static LocalText Purchases { get; } = new("Purchase bills", "فواتير الشراء");

    public static LocalText Debts { get; } = new("Debts", "الديون");

    public static LocalText DebtsTitle { get; } = new("Debts: who owes us", "الديون: ما لنا عند الآخرين");

    public static LocalText Warehouses { get; } = new("Warehouses", "المستودعات");

    public static LocalText SectionProfit { get; } = new("Section income and costs", "دخل ومصروف الأقسام");

    public static LocalText MonthClose { get; } = new("Month close", "إقفال الشهر");

    public static LocalText Setup { get; } = new("Accounting setup", "إعداد المحاسبة");

    // Shared

    public static LocalText Pounds { get; } = new("Pounds", "ليرة");

    public static LocalText Dollars { get; } = new("Dollars", "دولار");

    public static LocalText Amount { get; } = new("Amount", "المبلغ");

    public static LocalText AmountInSyp { get; } = new("In Syrian pounds", "بالليرة السورية");

    public static LocalText AmountInUsd { get; } = new("In US dollars", "بالدولار");

    public static LocalText Currency { get; } = new("Currency", "العملة");

    public static LocalText Box { get; } = new("Box", "الصندوق");

    /// <summary>0 = the box's balance.</summary>
    public static LocalText FromBoxLabel { get; } = new("From box", "من صندوق");

    public static LocalText BoxHolds { get; } = new("In it now: {0}", "فيه الآن: {0}");

    public static LocalText Section { get; } = new("Section", "القسم");

    public static LocalText SectionOptional { get; } = new("Section (optional)", "القسم (اختياري)");

    public static LocalText GeneralSection { get; } = new("General (no section)", "عام (بلا قسم)");

    public static LocalText Reason { get; } = new("Reason", "السبب");

    public static LocalText Open { get; } = new("Open", "فتح");

    public static LocalText Print { get; } = new("Print", "طباعة");

    public static LocalText PrintAfterSaving { get; } = new("Print after saving", "طباعة بعد الحفظ");

    public static LocalText CancelledPill { get; } = new("Cancelled", "ملغى");

    /// <summary>0 = the day, 1 = who, 2 = the reason.</summary>
    public static LocalText CancelledNote { get; } = new("Cancelled on {0} by {1}: {2}", "أُلغي بتاريخ {0} من قبل {1}: {2}");

    public static LocalText CancelledToast { get; } = new("Cancelled. Both records are kept.", "تم الإلغاء، والحركتان محفوظتان.");

    public static LocalText CancelMessage { get; } = new(
        "Nothing is deleted: a reversing movement is recorded today and both are kept. Write why.",
        "لا يُحذف شيء: تُسجَّل اليوم حركة معاكسة وتبقى الحركتان محفوظتين. اكتب السبب.");

    public static LocalText KeepIt { get; } = new("Keep it", "تراجع");

    public static LocalText NumberSign { get; } = new("No. {0}", "رقم {0}");

    public static LocalText Joined { get; } = new("{0} · {1}", "{0} · {1}");

    public static LocalText PickAccount { get; } = new("Choose a name in the list.", "اختر اسمًا من القائمة.");

    public static LocalText NoMovements { get; } = new("No movements in this period.", "لا توجد حركات في هذه الفترة.");

    public static LocalText ColumnWhat { get; } = new("What", "البيان");

    public static LocalText ColumnBy { get; } = new("By", "الموظف");

    public static LocalText ColumnBalanceAfter { get; } = new("Balance", "الرصيد");

    public static LocalText SearchName { get; } = new("Search by name or phone", "ابحث بالاسم أو الهاتف");

    public static LocalText AllTotal { get; } = new("Total: {0}", "المجموع: {0}");

    public static LocalText ShowInactive { get; } = new("Show the stopped ones", "إظهار الموقوفين");

    public static LocalText ActiveCheck { get; } = new("Active", "فعّال");

    // Warnings after saving (they never block)

    /// <summary>0 = the box, 1 = what it holds.</summary>
    public static LocalText WarnBoxBelowZero { get; } = new("Saved. {0} is now below zero: {1}.", "تم الحفظ. أصبح {0} تحت الصفر: {1}.");

    /// <summary>0 = the item, 1 = the quantity.</summary>
    public static LocalText WarnStockBelowZero { get; } = new("Saved. The stock of {0} is now below zero: {1}.", "تم الحفظ. أصبح مخزون {0} تحت الصفر: {1}.");

    /// <summary>0 = the item.</summary>
    public static LocalText WarnCostUnknown { get; } = new(
        "Saved. The cost of {0} is not known, so it moved to the other section with no cost.", "تم الحفظ. كلفة {0} غير معروفة، فانتقل إلى القسم الآخر بلا كلفة.");

    /// <summary>0 = the item, 1 = the quantity.</summary>
    public static LocalText WarnReturnAboveBought { get; } = new(
        "Saved. More of {0} went back than this bill has: {1} more.", "تم الحفظ. أُرجع من {0} أكثر مما في هذه الفاتورة بمقدار {1}.");

    /// <summary>0 = the name, 1 = the credit.</summary>
    public static LocalText WarnOverpaid { get; } = new("Saved. {0}: paid more than owed, {1} stays as credit.", "تم الحفظ. {0}: دُفع أكثر من المطلوب، ويبقى رصيد {1}.");

    /// <summary>0 = the name, 1 = the credit.</summary>
    public static LocalText WarnCarriedDebtSettled { get; } = new(
        "Cancelled. A later payroll already took what was carried over for {0}: the shop now owes {1} to this person. Add it as a bonus or cancel that payroll too.",
        "تم الإلغاء. راتب لاحق خصم المبلغ المُرحَّل على {0}: أصبح لهذا الشخص رصيد {1} على المحل. أضفه كمكافأة أو ألغِ دفع ذلك الراتب أيضًا.");
}

/// <summary>Cash boxes: balances, statement, transfer, opening balance, counts and handovers.</summary>
public static class CashBoxesText
{
    public static LocalText AllBoxes { get; } = new("All boxes", "كل الصناديق");

    public static LocalText Transfer { get; } = new("Transfer", "تحويل");

    public static LocalText TransferTitle { get; } = new("Transfer between boxes", "تحويل بين الصناديق");

    public static LocalText TransferNumber { get; } = new("Transfer no. {0}", "تحويل رقم {0}");

    public static LocalText CancelTransfer { get; } = new("Cancel the transfer", "إلغاء التحويل");

    public static LocalText CancelTitle { get; } = new("Cancel transfer no. {0}?", "إلغاء التحويل رقم {0}؟");

    public static LocalText FromBox { get; } = new("From box", "من صندوق");

    public static LocalText ToBox { get; } = new("To box", "إلى صندوق");

    public static LocalText SameBox { get; } = new("Choose another box.", "اختر صندوقًا آخر.");

    public static LocalText OpeningBalance { get; } = new("Opening balance", "الرصيد الافتتاحي");

    public static LocalText OpeningTitle { get; } = new("Opening balance · {0}", "الرصيد الافتتاحي · {0}");

    public static LocalText OpeningMessage { get; } = new(
        "What was in the box when you started using it here. Typing it again replaces the old one.",
        "المبلغ الذي كان في الصندوق عند بدء استخدامه هنا. إدخاله من جديد يستبدل القديم.");

    public static LocalText Counts { get; } = new("Handovers", "التسليم والاستلام");

    public static LocalText CountsTitle { get; } = new("Handovers · {0}", "التسليم والاستلام · {0}");

    public static LocalText CountsMessage { get; } = new("Who handed the box to whom, and what was counted.", "من سلّم الصندوق لمن، وماذا كان فيه عند العدّ.");

    public static LocalText NoCounts { get; } = new("No handovers in this period.", "لا توجد عمليات تسليم في هذه الفترة.");

    /// <summary>0 = who gave, 1 = who received.</summary>
    public static LocalText FromTo { get; } = new("{0} to {1}", "من {0} إلى {1}");

    public static LocalText Counted { get; } = new("Counted: {0}", "المعدود: {0}");

    public static LocalText Expected { get; } = new("Expected: {0}", "المفروض: {0}");

    public static LocalText Difference { get; } = new("Difference: {0}", "الفرق: {0}");

    public static LocalText NoDifference { get; } = new("Matches", "مطابق");

    /// <summary>0 = the staff member.</summary>
    public static LocalText OpenShift { get; } = new("Open shift: {0}", "وردية مفتوحة: {0}");

    /// <summary>0 = the staff member.</summary>
    public static LocalText HeldBy { get; } = new("With {0}", "بعهدة {0}");

    /// <summary>0 = the day, 1 = who.</summary>
    public static LocalText LastCount { get; } = new("Last counted {0} by {1}", "آخر عدّ {0} من {1}");

    public static LocalText KindCash { get; } = new("Cash", "نقدي");

    public static LocalText KindBank { get; } = new("Bank and cards", "بنك وبطاقات");
}

/// <summary>Vouchers: money in and money out.</summary>
public static class VouchersText
{
    public static LocalText MoneyIn { get; } = new("Money in", "قبض");

    public static LocalText MoneyOut { get; } = new("Money out", "دفع");

    public static LocalText All { get; } = new("All", "الكل");

    public static LocalText AllBoxes { get; } = new("All boxes", "كل الصناديق");

    public static LocalText Receipt { get; } = new("Receipt voucher", "سند قبض");

    public static LocalText Payment { get; } = new("Payment voucher", "سند دفع");

    public static LocalText ReceiptNumber { get; } = new("Receipt voucher no. {0}", "سند قبض رقم {0}");

    public static LocalText PaymentNumber { get; } = new("Payment voucher no. {0}", "سند دفع رقم {0}");

    public static LocalText ForWhat { get; } = new("For", "النوع");

    public static LocalText SupplierPayment { get; } = new("Supplier payment", "دفعة لمورّد");

    public static LocalText Expense { get; } = new("Expense", "مصروف");

    public static LocalText StaffAdvance { get; } = new("Staff advance", "سلفة لموظف");

    public static LocalText Withdrawal { get; } = new("Management's own withdrawal", "سحب خاص للإدارة");

    /// <summary>Under the form when it is a withdrawal.</summary>
    public static LocalText WithdrawalHint { get; } = new(
        "For the management itself. Rent and other costs are entered as an expense.", "للإدارة نفسها. الإيجار وباقي التكاليف تُسجَّل كمصروف.");

    public static LocalText DebtPayment { get; } = new("Debt payment", "تسديد دين");

    public static LocalText SupplierRefund { get; } = new("Money back from a supplier", "مبلغ مسترد من مورّد");

    public static LocalText Deposit { get; } = new("Management deposit", "إيداع من الإدارة");

    public static LocalText OtherReceipt { get; } = new("Other money in", "قبض آخر");

    public static LocalText Supplier { get; } = new("Supplier", "المورّد");

    public static LocalText Bill { get; } = new("Bill", "الفاتورة");

    public static LocalText NoBill { get; } = new("On the account (no bill)", "على الحساب (بلا فاتورة)");

    /// <summary>0 = the bill's number, 1 = what remains.</summary>
    public static LocalText BillChoice { get; } = new("No. {0} · {1} left", "رقم {0} · الباقي {1}");

    public static LocalText StaffMember { get; } = new("Staff member", "الموظف");

    public static LocalText WhoPays { get; } = new("Who pays", "من يدفع");

    public static LocalText PaidTo { get; } = new("Paid to (optional)", "المستلم (اختياري)");

    public static LocalText ReceivedFrom { get; } = new("Received from (optional)", "المسلِّم (اختياري)");

    public static LocalText ReasonOptional { get; } = new("Reason or note (optional)", "السبب أو ملاحظة (اختياري)");

    /// <summary>0 = the amount in the debt's currency.</summary>
    public static LocalText SettlesOther { get; } = new("Takes {0} off the debt at today's rate.", "يُحسم {0} من الدين بسعر اليوم.");

    public static LocalText Saved { get; } = new("Voucher no. {0} saved.", "تم حفظ السند رقم {0}.");

    public static LocalText Empty { get; } = new("No vouchers in this period.", "لا توجد سندات في هذه الفترة.");

    public static LocalText CancelTitle { get; } = new("Cancel voucher no. {0}?", "إلغاء السند رقم {0}؟");

    public static LocalText CancelVoucher { get; } = new("Cancel the voucher", "إلغاء السند");

    public static LocalText TotalIn { get; } = new("Money in: {0}", "المقبوض: {0}");

    public static LocalText TotalOut { get; } = new("Money out: {0}", "المدفوع: {0}");

    public static LocalText ColumnParty { get; } = new("Name and reason", "الاسم والسبب");

    public static LocalText NoName { get; } = new("No name", "بلا اسم");

    // The voucher on paper

    public static LocalText SlipFrom { get; } = new("Received from", "استلمنا من");

    public static LocalText SlipTo { get; } = new("Paid to", "دفعنا إلى");

    public static LocalText SlipFor { get; } = new("For", "وذلك عن");

    public static LocalText SlipBill { get; } = new("Bill", "الفاتورة");

    /// <summary>What the amount took off a debt in the other currency.</summary>
    public static LocalText SlipSettles { get; } = new("Counted as", "تُحسب");

    public static LocalText SlipRate { get; } = new("Exchange rate", "سعر الصرف");

    public static LocalText SlipBy { get; } = new("Recorded by", "سجّله");

    public static LocalText SignPayer { get; } = new("Paid by (signature)", "الدافع (التوقيع)");

    public static LocalText SignReceiver { get; } = new("Received by (signature)", "المستلم (التوقيع)");

    public static LocalText CreditPayback { get; } = new("Give a customer his credit back", "إرجاع رصيد لزبون");

    public static LocalText Purpose(VoucherPurpose purpose) => purpose switch
    {
        VoucherPurpose.SupplierPayment => SupplierPayment,
        VoucherPurpose.Expense => Expense,
        VoucherPurpose.StaffAdvance => StaffAdvance,
        VoucherPurpose.ManagementWithdrawal or VoucherPurpose.OtherPayment => Withdrawal, // the old "other payment" is one too
        VoucherPurpose.DebtPayment => DebtPayment,
        VoucherPurpose.CreditPayback => CreditPayback,
        VoucherPurpose.SupplierRefund => SupplierRefund,
        VoucherPurpose.ManagementDeposit => Deposit,
        _ => OtherReceipt,
    };
}

/// <summary>Suppliers and what we owe them.</summary>
public static class SuppliersText
{
    public static LocalText ListTitle { get; } = new("Suppliers", "المورّدون");

    public static LocalText Add { get; } = new("Add supplier", "إضافة مورّد");

    public static LocalText EditTitle { get; } = new("Edit supplier", "تعديل المورّد");

    public static LocalText Pay { get; } = new("Pay", "دفع");

    /// <summary>0 = the amount.</summary>
    public static LocalText WeOwe { get; } = new("We owe {0}", "علينا {0}");

    public static LocalText Credit { get; } = new("We have {0} with them", "لنا {0}");

    public static LocalText Settled { get; } = new("Nothing owed", "الحساب مسدّد");

    public static LocalText OpenBills { get; } = new("Unpaid bills: {0}", "فواتير غير مسدّدة: {0}");

    public static LocalText OwedBefore { get; } = new("Owed to them before today's records", "ما كان علينا له من قبل");

    public static LocalText OwedBeforeHint { get; } = new("Leave it empty when there is nothing.", "اتركه فارغًا إن لم يوجد شيء.");

    public static LocalText Payables { get; } = new("What we owe", "ما علينا");

    public static LocalText Empty { get; } = new("No suppliers yet.", "لا يوجد مورّدون بعد.");
}

/// <summary>Debts: staff and other people who owe us.</summary>
public static class DebtsText
{
    public static LocalText ListTitle { get; } = new("Who owes us", "من عليه دين");

    public static LocalText Receive { get; } = new("Receive a payment", "استلام دفعة");

    public static LocalText Advance { get; } = new("Staff advance", "سلفة لموظف");

    public static LocalText Trader { get; } = new("Trader: buys at the wholesale prices", "تاجر: يشتري بأسعار الجملة");

    public static LocalText AddPerson { get; } = new("Add a person", "إضافة شخص");

    public static LocalText EditPerson { get; } = new("Edit the person", "تعديل بيانات الشخص");

    public static LocalText Owes { get; } = new("Owes {0}", "عليه {0}");

    public static LocalText Credit { get; } = new("Has {0} with us", "له {0}");

    public static LocalText Settled { get; } = new("Nothing owed", "الحساب مسدّد");

    public static LocalText Staff { get; } = new("Staff", "موظف");

    public static LocalText Person { get; } = new("Other person", "شخص آخر");

    public static LocalText ShowSettled { get; } = new("Show the settled ones", "إظهار من سدّد");

    public static LocalText Receivables { get; } = new("Who owes us", "كشف الديون");

    public static LocalText Empty { get; } = new("Nobody owes us anything.", "لا أحد عليه دين.");
}

/// <summary>Section income and costs (the page id stays "section-profit"). No "profit" here: that word belongs to the gym's Profit page (A2).</summary>
public static class SectionProfitText
{
    public static LocalText Hint { get; } = new(
        "Net = revenue − purchases − goods from other sections − salaries − expenses ± cash differences. A bill counts on its date, paid or not.",
        "الصافي = الإيرادات − المشتريات − بضاعة من أقسام أخرى − الرواتب − المصاريف ± فروقات الصندوق. تُحسب الفاتورة بتاريخها، دُفعت أو لم تُدفع.");

    /// <summary>The cost of the goods a section got from other sections; below zero: it gave more than it got.</summary>
    public static LocalText GoodsMoved { get; } = new("Goods moved", "بضاعة منقولة");

    public static LocalText GoodsMovedHint { get; } = new(
        "Goods moved: the cost of what the section got from other sections (+) or gave them (−). Over the whole shop it is 0.",
        "بضاعة منقولة: كلفة ما استلمه القسم من أقسام أخرى (+) أو أعطاها (−). مجموعها في المحل كله صفر.");

    /// <summary>The last column: what is left of the section's income after its costs.</summary>
    public static LocalText Net { get; } = new("Net", "الصافي");

    public static LocalText Revenue { get; } = new("Revenue", "الإيرادات");

    /// <summary>0 = subscriptions, 1 = private training, 2 = sales.</summary>
    public static LocalText SalesPart { get; } = new("Sales {0}", "مبيعات {0}");

    public static LocalText RevenueParts { get; } = new("Subscriptions {0} · Private training {1} · Sales {2}", "اشتراكات {0} · تدريب خاص {1} · مبيعات {2}");

    public static LocalText Refunds { get; } = new("Refunds, already taken off the revenue", "المبالغ المستردة (محسومة من الإيرادات)");

    public static LocalText RawMaterials { get; } = new(
        "\"Raw materials\" expenses in this period: {0}. Goods entered as a purchase bill must not be entered as an expense too.",
        "مصاريف «مواد أولية» في هذه الفترة: {0}. البضاعة المسجّلة كفاتورة شراء لا تُسجَّل كمصروف أيضًا.");
}

/// <summary>Month close.</summary>
public static class MonthCloseText
{
    public static LocalText Hint { get; } = new(
        "Optional. In a closed month, nothing with money can be added, changed or cancelled. You can open it again at any time.",
        "اختياري. في الشهر المقفل لا يمكن إضافة أي حركة مالية أو تعديلها أو إلغاؤها. يمكنك فتحه من جديد في أي وقت.");

    public static LocalText ColumnMonth { get; } = new("Month", "الشهر");

    public static LocalText ColumnState { get; } = new("State", "الحالة");

    public static LocalText ColumnDetail { get; } = new("Last change", "آخر تغيير");

    public static LocalText OpenState { get; } = new("Open", "مفتوح");

    public static LocalText ClosedState { get; } = new("Closed", "مقفل");

    public static LocalText Close { get; } = new("Close the month", "إقفال الشهر");

    public static LocalText Reopen { get; } = new("Open again", "إعادة الفتح");

    public static LocalText CloseTitle { get; } = new("Close {0}?", "إقفال {0}؟");

    public static LocalText ReopenTitle { get; } = new("Open {0} again?", "إعادة فتح {0}؟");

    public static LocalText CloseMessage { get; } = new(
        "Sales, bills, vouchers, expenses and refunds dated in this month can no longer be added, changed or cancelled.",
        "لن يمكن بعد ذلك إضافة أو تعديل أو إلغاء مبيعات أو فواتير أو سندات أو مصاريف أو مبالغ مستردة بتاريخ هذا الشهر.");

    public static LocalText ReopenMessage { get; } = new("Its records can be changed again. Who opened it is kept.", "يصبح تعديل سجلاته ممكنًا من جديد، ويُحفظ اسم من فتحه.");

    /// <summary>0 = the day, 1 = who.</summary>
    public static LocalText ClosedBy { get; } = new("Closed {0} by {1}", "أقفله {1} في {0}");

    public static LocalText ReopenedBy { get; } = new("Opened again {0} by {1}", "أعاد فتحه {1} في {0}");

    public static LocalText Closed { get; } = new("{0} is closed.", "تم إقفال {0}.");

    public static LocalText Reopened { get; } = new("{0} is open again.", "تم فتح {0} من جديد.");
}

/// <summary>Setup: sections, boxes, warehouses, the box of each payment method.</summary>
public static class AccountingSetupText
{
    public static LocalText TabBoxes { get; } = new("Boxes", "الصناديق");

    public static LocalText TabSections { get; } = new("Sections", "الأقسام");

    public static LocalText TabWarehouses { get; } = new("Warehouses", "المستودعات");

    public static LocalText TabMethods { get; } = new("Payment methods", "طرق الدفع");

    public static LocalText HintBoxes { get; } = new(
        "A box is a drawer, a safe or a bank account. Choose its section, and who holds it.",
        "الصندوق درج أو خزنة أو حساب بنكي. اختر قسمه ومن يحمله.");

    public static LocalText HintSections { get; } = new(
        "Each section has its own box, warehouse, income and costs. A PC's section is chosen in its server settings.",
        "لكل قسم صندوقه ومستودعه ودخله ومصروفه. يُختار قسم كل جهاز من إعدادات الخادم فيه.");

    public static LocalText HintWarehouses { get; } = new(
        "One warehouse is the main one. New bills go to it unless you choose another.",
        "أحد المستودعات هو الرئيسي، وتدخل إليه الفواتير الجديدة ما لم تختر غيره.");

    public static LocalText HintMethods { get; } = new(
        "Cash goes to the box of the PC. Choose where the money of every other method goes.",
        "النقد يذهب إلى صندوق الجهاز. اختر أين تذهب أموال بقية الطرق.");

    public static LocalText Add { get; } = new("Add", "إضافة");

    public static LocalText AddBox { get; } = new("Add a box", "إضافة صندوق");

    public static LocalText EditBox { get; } = new("Edit the box", "تعديل الصندوق");

    public static LocalText AddSection { get; } = new("Add a section", "إضافة قسم");

    public static LocalText EditSection { get; } = new("Edit the section", "تعديل القسم");

    public static LocalText AddWarehouse { get; } = new("Add a warehouse", "إضافة مستودع");

    public static LocalText EditWarehouse { get; } = new("Edit the warehouse", "تعديل المستودع");

    public static LocalText EditMethod { get; } = new("The box of {0}", "صندوق {0}");

    public static LocalText Kind { get; } = new("Kind", "النوع");

    public static LocalText Holder { get; } = new("Who holds it (optional)", "بعهدة من (اختياري)");

    public static LocalText Nobody { get; } = new("Nobody in particular", "لا أحد محدد");

    public static LocalText NoSection { get; } = new("Management (no section)", "الإدارة (بلا قسم)");

    public static LocalText SectionWarehouse { get; } = new("Its warehouse", "مستودعه");

    public static LocalText NoWarehouse { get; } = new("The main warehouse", "المستودع الرئيسي");

    public static LocalText IsMain { get; } = new("This is the main warehouse", "هذا هو المستودع الرئيسي");

    public static LocalText MainPill { get; } = new("Main", "رئيسي");

    public static LocalText PcBox { get; } = new("The PC's box", "صندوق الجهاز");

    public static LocalText BankBox { get; } = new("The bank box", "صندوق البنك");

    public static LocalText ColumnDetail { get; } = new("Details", "التفاصيل");

    /// <summary>0 = the section.</summary>
    public static LocalText SectionOf { get; } = new("Section: {0}", "القسم: {0}");

    /// <summary>0 = the warehouse.</summary>
    public static LocalText WarehouseOf { get; } = new("Warehouse: {0}", "المستودع: {0}");

    /// <summary>0 = the box.</summary>
    public static LocalText BoxOf { get; } = new("Goes to: {0}", "تذهب إلى: {0}");
}
