using Gym.Domain;

namespace Gym.UI.Shell;

/// <summary>
/// What an app tells its first login of the day (owner, 2026-12-27: who attends without renewing): loads the notice, null
/// when there is nothing to say; "Show the list" opens <paramref name="PageId"/>. Only a login that may open that page gets it.
/// </summary>
public sealed record DailyNoticeSource(string PageId, Func<PageContext, Task<DailyNotice?>> LoadAsync);

/// <summary>The notice's title and text.</summary>
public sealed record DailyNotice(LocalText Title, LocalText Text)
{
    public DialogRequest ToDialog() => new()
    {
        Title = Title,
        Message = Text,
        PrimaryText = SyncText.ShowList,
        SecondaryText = CommonText.Close,
    };
}

/// <summary>When the day's notice is due: once per day, app and PC.</summary>
public static class DailyNoticeRule
{
    /// <summary>The notice's day starts here, so an app opened after midnight does not use up the next morning's notice.</summary>
    public static readonly TimeSpan DayStart = TimeSpan.FromHours(5);

    /// <summary>The day a notice shown at <paramref name="localNow"/> counts for.</summary>
    public static DateOnly DayOf(DateTime localNow) => DateOnly.FromDateTime(localNow - DayStart);

    /// <param name="lastShown">The day of the last notice on this PC, or null.</param>
    public static bool IsDue(DateOnly? lastShown, DateTime localNow) => lastShown != DayOf(localNow);
}
