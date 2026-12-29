using System.Globalization;
using System.Windows;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Attendance;

namespace Gym.Admin.Logic;

/// <summary>What a staff card of the sign-in page says.</summary>
public enum StaffSignInState
{
    /// <summary>Has a shift today and has not signed in yet.</summary>
    NotYet,

    In,

    Left,

    /// <summary>A day off or leave: may sign in all the same.</summary>
    Off,
}

/// <summary>One staff card: tapped, it signs the person in or out.</summary>
public sealed record StaffSignInCard(int StaffId, string Name, StaffSignInState State, string Detail)
{
    /// <summary>The first letter of the name, in the round badge.</summary>
    public string Initial { get; } = Name.Trim().Length > 0 ? Name.Trim()[..1] : "?";

    public FlowDirection NameDirection => BidiText.HasRtl(Name) ? UiLanguage.Instance.FlowDirection : FlowDirection.LeftToRight;
}

/// <summary>The sign-in page without its controls: the cards from today's attendance days, and what Enter does.</summary>
public static class StaffSignInLogic
{
    /// <summary>The cards whose name fits <paramref name="query"/>: not signed in yet first (earliest shift), then in, left, off.</summary>
    public static IReadOnlyList<StaffSignInCard> Cards(IEnumerable<AttendanceDayDto> today, string? query, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(today);
        var words = SearchText.Normalize(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return today
            .Where(d => d.Status != AttendanceDayStatus.NotEmployed)
            .Where(d => words.All(SearchText.Normalize(d.StaffName).Contains))
            .Select(d => (Day: d, State: StateOf(d)))
            .OrderBy(x => x.State)
            .ThenBy(x => x.State == StaffSignInState.NotYet ? x.Day.ShiftStart : null)
            .ThenBy(x => x.Day.StaffName, StringComparer.CurrentCulture)
            .Select(x => new StaffSignInCard(x.Day.StaffId, x.Day.StaffName, x.State, BidiText.FixNumbers(Detail(x.Day, x.State, language), language)))
            .ToList();
    }

    public static StaffSignInState StateOf(AttendanceDayDto day)
    {
        ArgumentNullException.ThrowIfNull(day);
        return day.Punches.Count % 2 == 1 ? StaffSignInState.In
            : day.Punches.Count > 0 ? StaffSignInState.Left
            : day.ShiftStart is not null && day.Status is AttendanceDayStatus.Upcoming or AttendanceDayStatus.Absent ? StaffSignInState.NotYet
            : StaffSignInState.Off;
    }

    /// <summary>
    /// What Enter in the field sends: the text of a card or an ID number goes the kiosk's way; a name signs in the only
    /// person it fits; null while it fits nobody or several (the person taps the card).
    /// </summary>
    public static PunchRequest? RequestFor(string? text, IReadOnlyList<StaffSignInCard> shown, string station)
    {
        ArgumentNullException.ThrowIfNull(shown);
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return KioskInput.RequestFor(KioskInput.Classify(text), station)
               ?? (shown.Count == 1 ? new PunchRequest(station, StaffId: shown[0].StaffId) : null);
    }

    private static string Detail(AttendanceDayDto day, StaffSignInState state, AppLanguage language) => state switch
    {
        StaffSignInState.In => KioskText.Since.Format(language, DateText.Time(day.Punches.OrderBy(p => p.At).Last().At)),
        StaffSignInState.Left => StaffSignInText.LeftAt.Format(language, DateText.Time(day.Punches.OrderBy(p => p.At).Last().At)),
        StaffSignInState.NotYet when day.ShiftStart is { } start => StaffSignInText.NotYetShift.Format(language, start.ToString("HH:mm", CultureInfo.InvariantCulture)),
        _ => (day.Leave is not null || day.LeaveTypeId is not null ? StaffSignInText.OnLeave : StaffSignInText.DayOff).For(language),
    };
}

public static class StaffSignInText
{
    public static LocalText Title { get; } = new("Sign in staff", "تسجيل الدوام");

    public static LocalText TapTitle { get; } = new("Tap your card", "اضغط على بطاقتك");

    public static LocalText Hint { get; } = new("Or type a name or an ID number, then press Enter.", "أو اكتب الاسم أو الرقم الوطني ثم اضغط Enter.");

    public static LocalText Placeholder { get; } = new("Name or ID number", "الاسم أو الرقم الوطني");

    public static LocalText InNow { get; } = new("In now {0}", "موجود الآن {0}");

    public static LocalText NotYet { get; } = new("Not signed in yet {0}", "لم يسجّل بعد {0}");

    public static LocalText NotYetShift { get; } = new("Not yet · from {0}", "لم يسجّل بعد · من {0}");

    public static LocalText LeftAt { get; } = new("Left at {0}", "خرج {0}");

    public static LocalText DayOff { get; } = new("Day off", "يوم عطلة");

    public static LocalText OnLeave { get; } = new("On leave", "في إجازة");

    public static LocalText NoMatch { get; } = new(
        "Nobody has this name. For an ID number press Enter.", "لا يوجد موظف بهذا الاسم. إذا كان رقمًا وطنيًا اضغط Enter.");

    public static LocalText OpenCamera { get; } = new("Open the camera", "تشغيل الكاميرا");

    public static LocalText CloseCamera { get; } = new("Close the camera", "إيقاف الكاميرا");
}
