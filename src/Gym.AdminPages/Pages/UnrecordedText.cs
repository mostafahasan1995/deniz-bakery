using Gym.UI;

namespace Gym.Admin.Pages;

/// <summary>The strings of the page of goods sold above the recorded stock, and its notice on the dashboard.</summary>
public static class UnrecordedText
{
    public static LocalText Page { get; } = new("Unrecorded sales", "مبيعات غير مسجلة");

    public static LocalText Hint { get; } = new(
        "Sold above the recorded stock. The reason is one of: goods from the workshop or a return that nobody entered, goods that are not the shop's, or a mistake.",
        "بيع أكثر من الكمية المسجلة. السبب واحد من: بضاعة من الورشة أو مرتجع لم يُسجَّل، بضاعة ليست للمحل، أو خطأ.");

    public static LocalText AllCashiers { get; } = new("All cashiers", "كل الكاشيرية");

    public static LocalText When { get; } = new("Date", "التاريخ");

    public static LocalText Quantity { get; } = new("Above stock", "فوق المخزون");

    public static LocalText Sale { get; } = new("Sale", "رقم البيع");

    public static LocalText Cashier { get; } = new("Cashier", "الكاشير");

    public static LocalText PerCashier { get; } = new("Total per cashier", "المجموع لكل كاشير");

    /// <summary>0 = how many sales.</summary>
    public static LocalText InSales { get; } = new("Sales: {0}", "عدد المبيعات: {0}");

    public static LocalText Empty { get; } = new("Nothing was sold above the recorded stock in these days.", "لم يُبَع شيء فوق المخزون المسجل في هذه الأيام.");

    /// <summary>0 = how many items.</summary>
    public static LocalText BelowZero { get; } = new("Items below zero: {0}", "أصناف تحت الصفر: {0}");

    public static LocalText BelowZeroHint { get; } = new(
        "More was sold than was entered. Correct the quantities or do a stock count. Who sold it: Unrecorded sales.",
        "بيع أكثر مما سُجِّل. يرجى تصحيح الكميات أو إجراء جرد. مَن باعها: صفحة مبيعات غير مسجلة.");
}
