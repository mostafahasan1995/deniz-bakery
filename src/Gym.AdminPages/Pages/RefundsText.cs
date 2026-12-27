using Gym.UI;

namespace Gym.Admin.Pages;

/// <summary>Texts of the Refunds page and the refund forms (A1).</summary>
public static class RefundsText
{
    public static LocalText Page { get; } = new("Refunds", "المسترجعات");

    public static LocalText TabSales { get; } = new("Sales", "المبيعات");

    public static LocalText TabRefunds { get; } = new("Refunds", "المسترجعات");

    public static LocalText Refund { get; } = new("Refund", "إرجاع");

    public static LocalText RefundMoney { get; } = new("Give the money back", "إعادة المبلغ");

    /// <summary>0 = the receipt number.</summary>
    public static LocalText SaleTitle { get; } = new("Refund receipt {0}", "إرجاع الإيصال {0}");

    /// <summary>0 = "Membership · 1 month".</summary>
    public static LocalText SubscriptionTitle { get; } = new("Refund · {0}", "إعادة مبلغ · {0}");

    public static LocalText SaleMessage { get; } = new(
        "Write how many of each item came back. Damaged ones do not go back to the stock.", "اكتب عدد القطع المُرجعة من كل صنف. القطع التالفة لا تعود إلى المخزون.");

    /// <summary>0 = left to refund.</summary>
    public static LocalText Left { get; } = new("up to {0}", "حتى {0}");

    public static LocalText AlreadyRefunded { get; } = new("Already refunded", "أُرجع سابقًا");

    public static LocalText UpToLeft { get; } = new("Not more than was sold.", "ليس أكثر مما بيع.");

    public static LocalText Damaged { get; } = new("Damaged", "تالف");

    /// <summary>0 = the amount.</summary>
    public static LocalText GivesBack { get; } = new("To give back: {0}", "المبلغ المُعاد: {0}");

    /// <summary>0 = the amount, 1 = the name.</summary>
    public static LocalText OffDebt { get; } = new("Taken off what {1} owes: {0}", "يُخصم من دين {1}: {0}");

    public static LocalText NothingLeft { get; } = new("Everything in this receipt was refunded already.", "كل أصناف هذا الإيصال أُرجعت سابقًا.");

    /// <summary>0 = the refund's number.</summary>
    public static LocalText Saved { get; } = new("Refund no. {0} saved.", "تم حفظ الاسترجاع رقم {0}.");

    /// <summary>0 = what was paid.</summary>
    public static LocalText Paid { get; } = new("Paid: {0}", "المدفوع: {0}");

    /// <summary>0 = what was given back before.</summary>
    public static LocalText Before { get; } = new("Given back before: {0}", "أُعيد سابقًا: {0}");

    public static LocalText EndNow { get; } = new("End it today", "إنهاؤه اليوم");

    /// <summary>0 = the number.</summary>
    public static LocalText Number { get; } = new("Refund no. {0}", "استرجاع رقم {0}");

    /// <summary>0 = the receipt number.</summary>
    public static LocalText OfReceipt { get; } = new("Receipt {0}", "الإيصال {0}");

    /// <summary>0 = the member.</summary>
    public static LocalText OfMember { get; } = new("Subscription of {0}", "اشتراك {0}");

    public static LocalText OnAccount { get; } = new("On account: {0}", "على الحساب: {0}");

    public static LocalText OffTheDebt { get; } = new("Off the debt", "خُصم من الدَّين");

    public static LocalText ColumnDetails { get; } = new("Details", "التفاصيل");

    /// <summary>0 = the amount.</summary>
    public static LocalText Total { get; } = new("Given back: {0}", "المُعاد: {0}");

    public static LocalText SalesHint { get; } = new("Find the receipt, then press Refund.", "ابحث عن الإيصال ثم اضغط إرجاع.");

    public static LocalText SearchSale { get; } = new("Receipt number or cashier", "رقم الإيصال أو اسم الكاشير");

    public static LocalText NoSales { get; } = new("No sales in this period.", "لا توجد مبيعات في هذه الفترة.");

    public static LocalText NoRefunds { get; } = new("No refunds in this period.", "لا توجد مسترجعات في هذه الفترة.");
}
