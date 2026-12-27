using Gym.UI;

namespace Gym.Reception;

/// <summary>The strings of the reception's cash box page (A1); the forms and figures use <see cref="Gym.UI.Station.ShiftText"/>.</summary>
public static class ReceptionShiftText
{
    public static LocalText Page { get; } = new("Cash box", "صندوق الاستقبال");

    public static LocalText NoShiftOpen { get; } = new("No shift is open", "لا توجد وردية مفتوحة");

    public static LocalText NoShiftHint { get; } = new("Open the shift with what is in the box now.", "افتح الوردية بما في الصندوق الآن.");

    public static LocalText NoShifts { get; } = new("No shifts yet", "لا توجد ورديات بعد");

    public static LocalText Open { get; } = new("Open", "مفتوحة");

    public static LocalText Closed { get; } = new("Closed", "مغلقة");

    public static LocalText Short { get; } = new("Cash short", "نقص في النقد");

    /// <summary>0 = date and time.</summary>
    public static LocalText OpenedAt { get; } = new("Opened {0}", "فُتحت {0}");

    /// <summary>0 = date and time opened, 1 = time closed.</summary>
    public static LocalText OpenedClosed { get; } = new("Opened {0}, closed {1}", "فُتحت {0}، أُغلقت {1}");

    public static LocalText Moves { get; } = new("What came in and went out", "ما دخل وما خرج");

    public static LocalText NoMoves { get; } = new("No cash in or out yet.", "لا حركة نقد بعد.");

    /// <summary>0 = the amount.</summary>
    public static LocalText NotCash { get; } = new("Paid by card or transfer (not in the box): {0}", "مدفوع ببطاقة أو تحويل (ليس في الصندوق): {0}");

    public static LocalText PastShifts { get; } = new("Past shifts", "الورديات السابقة");
}
