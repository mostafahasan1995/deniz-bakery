namespace Gym.UI.Station;

/// <summary>The strings of opening, counting and handing over a cash box (A1): the same on the tills and at the reception.</summary>
public static class ShiftText
{
    public static LocalText Pounds { get; } = new("Syrian pounds", "ليرة سورية");

    public static LocalText Dollars { get; } = new("US dollars", "دولار أمريكي");

    public static LocalText Opening { get; } = new("At the start", "عند البداية");

    public static LocalText In { get; } = new("Cash in", "النقد الداخل");

    public static LocalText Out { get; } = new("Cash out", "النقد الخارج");

    public static LocalText Expected { get; } = new("What should be in the box", "المفروض وجوده في الصندوق");

    /// <summary>The short form of <see cref="Expected"/> (a tile, the printed report).</summary>
    public static LocalText ShouldBe { get; } = new("Should be in the box", "المفروض في الصندوق");

    public static LocalText Counted { get; } = new("Counted", "المعدود");

    public static LocalText NotCounted { get; } = new("Not counted", "لم يُعَدّ");

    public static LocalText Difference { get; } = new("Difference", "الفرق");

    public static LocalText OpenTitle { get; } = new("Open the shift", "فتح الوردية");

    public static LocalText Open { get; } = new("Open the shift", "فتح الوردية");

    public static LocalText OpenMessage { get; } = new("Count what is in the box now, each currency on its own.", "عُدّ ما في الصندوق الآن، كل عملة لوحدها.");

    /// <summary>0 = the amounts, 1 = when.</summary>
    public static LocalText LastCount { get; } = new("At the last count: {0} ({1})", "في آخر عدّ: {0} ({1})");

    /// <summary>What the box should hold when a shift opens.</summary>
    public static LocalText SystemSays { get; } = new("In the box by the system", "في الصندوق حسب النظام");

    public static LocalText FirstCount { get; } = new(
        "This box was never counted: what you write is its starting amount.", "لم يُعدّ هذا الصندوق من قبل: ما تكتبه هو رصيده الأول.");

    /// <summary>What was counted at the opening less what the system said then.</summary>
    public static LocalText OpeningDifference { get; } = new("Difference at the start", "الفرق عند البداية");

    /// <summary>0 = "Short 5,000 SYP".</summary>
    public static LocalText OpeningDifferenceLine { get; } = new("At the start: {0}", "عند البداية: {0}");

    public static LocalText OpeningRequired { get; } = new("Write what is in the box, 0 when it is empty.", "اكتب ما في الصندوق، أو 0 إذا كان فارغًا.");

    public static LocalText Opened { get; } = new("The shift is open.", "تم فتح الوردية.");

    public static LocalText CloseTitle { get; } = new("Count the box and close", "عدّ الصندوق وإغلاق الوردية");

    public static LocalText CountAndClose { get; } = new("Count and close", "العدّ والإغلاق");

    public static LocalText Close { get; } = new("Close the shift", "إغلاق الوردية");

    public static LocalText Closed { get; } = new("The shift is closed.", "تم إغلاق الوردية.");

    /// <summary>0 = the name.</summary>
    public static LocalText ClosedAndHanded { get; } = new("The shift is closed. The box is with {0} now.", "تم إغلاق الوردية. الصندوق الآن مع {0}.");

    public static LocalText CountHint { get; } = new("Leave both empty to close without a count.", "اترك الخانتين فارغتين للإغلاق بدون عدّ.");

    /// <summary>0 = the amount.</summary>
    public static LocalText Short { get; } = new("Short {0}", "نقص {0}");

    /// <summary>0 = the amount.</summary>
    public static LocalText Extra { get; } = new("Extra {0}", "زيادة {0}");

    public static LocalText Matches { get; } = new("Matches", "مطابق");

    public static LocalText HandTo { get; } = new("Hand the box to", "تسليم الصندوق إلى");

    public static LocalText Nobody { get; } = new("Nobody now", "لا أحد الآن");

    /// <summary>0 = the name.</summary>
    public static LocalText HandedTo { get; } = new("Handed to {0}", "سُلِّم إلى {0}");

    public static LocalText GoodsCount { get; } = new("Stock count of this shift", "جرد البضاعة في هذه الوردية");

    public static LocalText NoGoodsCount { get; } = new("Without a stock count", "بدون جرد بضاعة");

    public static LocalText GoodsCountHint { get; } = new("To count the goods too, do it first on the Stock count page.", "لجرد البضاعة أيضًا، نفّذه أولًا من صفحة جرد المخزون.");

    /// <summary>0 = the count's number, 1 = the time.</summary>
    public static LocalText GoodsCountChoice { get; } = new("Count no. {0} · {1}", "جرد رقم {0} · {1}");

    public static LocalText Note { get; } = new("Note (optional)", "ملاحظة (اختيارية)");

    public static LocalText Provisional { get; } = new(
        "This PC's own figure. The server confirms it when everything is sent.", "هذا الرقم حسب هذا الجهاز فقط، ويؤكده الخادم بعد إرسال كل العمليات.");

    public static LocalText InvalidPounds { get; } = new("Enter a whole amount, e.g. 150,000", "أدخل مبلغًا صحيحًا، مثل 150,000");

    public static LocalText InvalidDollars { get; } = new("Enter an amount, e.g. 12.50", "أدخل مبلغًا، مثل 12.50");
}
