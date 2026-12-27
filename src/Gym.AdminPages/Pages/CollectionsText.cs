using Gym.UI;

namespace Gym.Admin.Pages;

/// <summary>
/// Emptying the boxes (A2: the manager counts every box, takes the money and leaves the change), and the log of all boxes
/// together. Words for someone who is not an accountant.
/// </summary>
public static class CollectionsText
{
    public static LocalText Page { get; } = new("Emptying the boxes", "تفريغ الصناديق");

    public static LocalText Empty { get; } = new("Empty the boxes", "تفريغ الصناديق");

    public static LocalText Message { get; } = new(
        "Tick the boxes, write what you counted and what you take. The rest stays in the box. A box nobody counted is saved as not counted.",
        "اختر الصناديق، واكتب المبلغ المعدود والمبلغ الذي ستأخذه. الباقي يبقى في الصندوق. الصندوق الذي لم يُعدّ يُحفظ «بدون جرد».");

    public static LocalText IntoBox { get; } = new("The money goes to", "يُنقل المال إلى");

    public static LocalText TakenBy { get; } = new("Taken by", "المستلم");

    public static LocalText TakeAll { get; } = new("Take everything", "خذ كل المبالغ");

    public static LocalText TakeNothing { get; } = new("Take nothing", "دون أخذ مبالغ");

    /// <summary>One click for all boxes: each one was counted and holds what its counted fields say.</summary>
    public static LocalText AllMatch { get; } = new("I counted all, they match", "عددت الكل وهو مطابق");

    /// <summary>The tick under a box's name: it was counted (it ticks itself when an amount is typed).</summary>
    public static LocalText Counted { get; } = new("I counted it", "تم العدّ");

    public static LocalText NotCounted { get; } = new("Not counted", "بدون جرد");

    /// <summary>0 = how many boxes were counted, 1 = of how many.</summary>
    public static LocalText CountedOf { get; } = new("{0} of {1} counted", "جُرد {0} من {1}");

    public static LocalText ColumnBox { get; } = new("Box", "الصندوق");

    public static LocalText ColumnSystem { get; } = new("By the system", "حسب النظام");

    public static LocalText ColumnCounted { get; } = new("Counted", "المعدود");

    public static LocalText ColumnTaken { get; } = new("Taken", "المأخوذ");

    public static LocalText ColumnStays { get; } = new("Stays", "الباقي");

    public static LocalText ColumnDifference { get; } = new("Difference", "الفرق");

    public static LocalText Total { get; } = new("Total", "المجموع");

    /// <summary>Under the name of the box the money goes to.</summary>
    public static LocalText Receives { get; } = new("Receives the money", "يستلم المبالغ");

    public static LocalText ChooseBox { get; } = new("Choose at least one box.", "اختر صندوقًا واحدًا على الأقل.");

    public static LocalText CheckAmounts { get; } = new("Check the amounts marked in red.", "راجع المبالغ المعلّمة بالأحمر.");

    /// <summary>0 = the box: more is taken than was counted. It never blocks.</summary>
    public static LocalText TakesMore { get; } = new("{0}: you take more than you counted.", "{0}: المبلغ المأخوذ أكبر من المعدود.");

    /// <summary>For a screen reader: 0 = the column, 1 = the box, 2 = the currency.</summary>
    public static LocalText InputName { get; } = new("{0}, {1}, {2}", "{0}، {1}، {2}");

    /// <summary>0 = the number.</summary>
    public static LocalText Saved { get; } = new("Saved as no. {0}.", "تم الحفظ برقم {0}.");

    /// <summary>0 = the number.</summary>
    public static LocalText Number { get; } = new("No. {0}", "رقم {0}");

    /// <summary>The title on the printed receipt; 0 = the number.</summary>
    public static LocalText SlipTitle { get; } = new("Receipt for emptying the boxes no. {0}", "إيصال تفريغ الصناديق رقم {0}");

    public static LocalText SlipTotal { get; } = new("Total taken", "مجموع المبالغ المأخوذة");

    public static LocalText SlipDifference { get; } = new("Total difference", "مجموع الفروق");

    /// <summary>0 = the employee of a box, who gives the money.</summary>
    public static LocalText SignGiver { get; } = new("Given by: {0}", "المسلّم: {0}");

    public static LocalText SignGiverBlank { get; } = new("Given by", "المسلّم");

    /// <summary>0 = who took the money.</summary>
    public static LocalText SignTaker { get; } = new("Received by: {0}", "المستلم: {0}");

    public static LocalText Cancel { get; } = new("Cancel it", "إلغاء التفريغ");

    /// <summary>0 = the number.</summary>
    public static LocalText CancelTitle { get; } = new("Cancel no. {0}?", "إلغاء التفريغ رقم {0}؟");

    public static LocalText EmptyList { get; } = new("The boxes were not emptied in this period.", "لم تُفرَّغ الصناديق في هذه الفترة.");

    public static LocalText ColumnWhen { get; } = new("When", "الوقت");

    public static LocalText ColumnBoxes { get; } = new("Boxes", "الصناديق");

    /// <summary>0 = who took it, 1 = the box it went to.</summary>
    public static LocalText ByInto { get; } = new("{0} · into {1}", "{0} · إلى {1}");

    /// <summary>0 = the amounts.</summary>
    public static LocalText TotalTaken { get; } = new("Taken: {0}", "المأخوذ: {0}");

    /// <summary>0 = the amounts.</summary>
    public static LocalText TotalDifference { get; } = new("Differences: {0}", "الفروق: {0}");

    // The statement and the log of all boxes

    /// <summary>The kind of a movement made by emptying the boxes.</summary>
    public static LocalText Movement { get; } = new("Emptying the boxes", "تفريغ الصناديق");

    /// <summary>0 = the box the money went to.</summary>
    public static LocalText ToBox { get; } = new("to {0}", "إلى {0}");

    /// <summary>0 = the box the money came from.</summary>
    public static LocalText FromBox { get; } = new("from {0}", "من {0}");

    public static LocalText Transfers { get; } = new("Between boxes", "بين الصناديق");

    public static LocalText AllTogether { get; } = new("All boxes together", "كل الصناديق معًا");

    public static LocalText AllTogetherHint { get; } = new("Every movement, with filters", "كل الحركات مع التصفية");

    public static LocalText AllKinds { get; } = new("All kinds", "كل الأنواع");

    public static LocalText AllStaff { get; } = new("All employees", "كل الموظفين");

    public static LocalText Search { get; } = new("Item, name, number", "صنف، اسم، رقم");

    public static LocalText ShowMovements { get; } = new("Movements", "الحركات");

    public static LocalText ShowKinds { get; } = new("Totals by kind", "المجاميع حسب النوع");

    public static LocalText ColumnKind { get; } = new("Kind", "النوع");

    public static LocalText ColumnBoxBy { get; } = new("Box and employee", "الصندوق والموظف");

    public static LocalText ColumnDetails { get; } = new("What for", "التفاصيل");

    public static LocalText TotalKinds { get; } = new("Total without the transfers", "المجموع دون التحويلات");

    /// <summary>0 = the amounts: as much came into boxes as left others.</summary>
    public static LocalText TransfersBoth { get; } = new("Moved between boxes, not counted here: {0}", "تحويلات بين الصناديق، غير محسوبة هنا: {0}");

    /// <summary>0 = moved in, 1 = moved out.</summary>
    public static LocalText TransfersNote { get; } = new(
        "Moved between boxes, not in these totals: in {0}, out {1}", "تحويلات بين الصناديق خارج هذه المجاميع: داخل {0}، خارج {1}");

    public static LocalText LogTitle { get; } = new("Movements of the boxes", "حركات الصناديق");

    // A sale's receipt

    /// <summary>0 = the number.</summary>
    public static LocalText SaleTitle { get; } = new("Receipt no. {0}", "الإيصال رقم {0}");

    public static LocalText SaleReceipt { get; } = new("Sale receipt", "إيصال بيع");

    public static LocalText Cashier { get; } = new("Cashier", "الكاشير");

    public static LocalText Station { get; } = new("PC", "الجهاز");

    public static LocalText OnAccountOf { get; } = new("On the account of", "على حساب");

    public static LocalText Price { get; } = new("Price", "السعر");

    public static LocalText PaidWith { get; } = new("Paid", "المدفوع");
}
