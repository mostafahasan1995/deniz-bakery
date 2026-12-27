using Gym.UI;
using Gym.UI.Station;

namespace Gym.Admin.Pages;

/// <summary>Texts of the Refunds page and the refund forms (A1).</summary>
public static class RefundsText
{
    public static LocalText Page { get; } = new("Refunds", "المسترجعات");

    public static LocalText TabSales { get; } = new("Sales", "المبيعات");

    public static LocalText TabRefunds { get; } = new("Refunds", "المسترجعات");

    public static LocalText Refund => RefundText.Refund;

    public static LocalText RefundMoney { get; } = new("Give the money back", "إعادة المبلغ");

    /// <summary>0 = the receipt number.</summary>
    public static LocalText SaleTitle => RefundText.SaleTitle;

    /// <summary>0 = "Membership · 1 month".</summary>
    public static LocalText SubscriptionTitle { get; } = new("Refund · {0}", "إعادة مبلغ · {0}");

    public static LocalText SaleMessage => RefundText.SaleMessage;

    /// <summary>0 = left to refund.</summary>
    public static LocalText Left => RefundText.Left;

    public static LocalText AlreadyRefunded => RefundText.AlreadyRefunded;

    public static LocalText UpToLeft => RefundText.UpToLeft;

    public static LocalText Damaged => RefundText.Damaged;

    /// <summary>0 = the amount.</summary>
    public static LocalText GivesBack => RefundText.GivesBack;

    /// <summary>0 = the amount, 1 = the name.</summary>
    public static LocalText OffDebt => RefundText.OffDebt;

    public static LocalText NothingLeft => RefundText.NothingLeft;

    /// <summary>0 = the refund's number.</summary>
    public static LocalText Saved => RefundText.Saved;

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
