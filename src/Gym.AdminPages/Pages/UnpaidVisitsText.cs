using Gym.UI;

namespace Gym.Admin.Pages;

/// <summary>The strings of "attending without renewing": the list, the dashboard card and the day's first notice.</summary>
public static class UnpaidVisitsText
{
    /// <summary>The sidebar name (the owner's words in Arabic).</summary>
    public static LocalText Page { get; } = new("Attending unpaid", "عم يداوموا بلا تجديد");

    public static LocalText Title { get; } = new("Attending without renewing", "عم يداوموا بلا تجديد");

    public static LocalText TitleCount { get; } = new("Attending without renewing: {0}", "عم يداوموا بلا تجديد: {0}");

    public static LocalText Hint { get; } = new(
        "They came after their membership ended and have not renewed yet. The renewal starts on the first day attended.",
        "داوموا بعد انتهاء اشتراكهم ولم يجدّدوا بعد. يبدأ التجديد من أول يوم دوام.");

    public static LocalText ThreeOrMore { get; } = new("3 days or more", "3 أيام أو أكثر");

    public static LocalText TwoDays { get; } = new("2 days", "يومان");

    public static LocalText OneDay { get; } = new("1 day", "يوم واحد");

    public static LocalText ColumnMember { get; } = new("Member", "المشترك");

    public static LocalText ColumnPhone { get; } = new("Phone", "الهاتف");

    public static LocalText ColumnEnded { get; } = new("Ended on", "انتهى في");

    public static LocalText ColumnFirst { get; } = new("First day attended", "أول يوم دوام");

    public static LocalText ColumnLast { get; } = new("Last day attended", "آخر يوم دوام");

    public static LocalText ColumnDays { get; } = new("Days attended", "أيام الدوام");

    public static LocalText EmptyTitle { get; } = new("Nobody attends without renewing", "لا أحد يداوم بلا تجديد");

    public static LocalText EmptyText { get; } = new(
        "A member who comes after his membership ended shows up here until he renews.",
        "يظهر هنا من يداوم بعد انتهاء اشتراكه إلى أن يجدّد.");
}
