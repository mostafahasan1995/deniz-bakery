using System.Globalization;
using Gym.Contracts;

namespace Gym.UI.Updates;

/// <summary>The one-press update (docs/PLAN.md "One-press update"): the button, the notices and the results.</summary>
public static class UpdateText
{
    /// <summary>{0} = the new version, here and below.</summary>
    public static LocalText Button { get; } = new("Update to {0}", "تحديث إلى {0}");

    public static LocalText Updating { get; } = new("Updating…", "جارٍ التحديث…");

    public static LocalText ConfirmTitle { get; } = new("Update the gym to {0}?", "تحديث النادي إلى {0}؟");

    public static LocalText ConfirmText { get; } = new(
        "The server is away for a few minutes. Reception and the cafeteria keep working, then every PC updates by itself. All data and settings stay.",
        "يتوقف الخادم بضع دقائق. يستمر العمل في الاستقبال والكافتيريا، ثم يُحدَّث كل جهاز تلقائيًا. تبقى كل البيانات والإعدادات.");

    public static LocalText ConfirmButton { get; } = new("Update now", "حدّث الآن");

    /// <summary>{1} = the time left, "1:45".</summary>
    public static LocalText StationCounting { get; } = new(
        "This PC updates to {0} in {1}. The app opens again by itself.",
        "يُحدَّث هذا الجهاز إلى {0} خلال {1}. يُفتح البرنامج من جديد تلقائيًا.");

    public static LocalText StationWaiting { get; } = new(
        "The update to {0} starts when the open work is finished.",
        "يبدأ التحديث إلى {0} بعد إنهاء العمل المفتوح.");

    public static LocalText StationGoing { get; } = new(
        "Updating now. The app opens again by itself.",
        "جارٍ التحديث الآن. يُفتح البرنامج من جديد تلقائيًا.");

    public static LocalText Now { get; } = new("Now", "الآن");

    public static LocalText Later { get; } = new("Later", "لاحقًا");

    /// <summary>The server is about to restart. {1} = the time left.</summary>
    public static LocalText ServerSoon { get; } = new(
        "The system updates to {0} in {1}. Save your work.",
        "يُحدَّث النظام إلى {0} خلال {1}. احفظ عملك.");

    public static LocalText ServerSoonStation { get; } = new(
        "The server is updating for a few minutes. Keep working: everything is saved on this PC.",
        "الخادم قيد التحديث لبضع دقائق. تابع العمل: كل شيء يُحفظ على هذا الجهاز.");

    public static LocalText Succeeded { get; } = new("The gym was updated to {0}.", "تم تحديث النادي إلى {0}.");

    public static LocalText Cancelled { get; } = new(
        "The update to {0} did not start. Nothing was changed.",
        "لم يبدأ التحديث إلى {0}. لم يتغيّر شيء.");

    public static LocalText RolledBack { get; } = new(
        "The update to {0} did not work. The old version is back with all its data.",
        "لم ينجح التحديث إلى {0}. عادت النسخة السابقة مع كل بياناتها.");

    public static LocalText RollbackFailed { get; } = new(
        "The update to {0} did not work, and the old version did not come back completely. Check the server PC.",
        "لم ينجح التحديث إلى {0}، ولم تعد النسخة السابقة كاملة. تحقّق من جهاز الخادم.");

    /// <summary>An app started while the setup runs.</summary>
    public static LocalText InProgress { get; } = new(
        "An update is running on this PC. Open the app again in a few minutes.",
        "يجري تحديث هذا الجهاز الآن. افتح البرنامج من جديد بعد بضع دقائق.");

    // The download

    public static LocalText Downloading { get; } = new("An update is available, downloading", "في تحديث جديد، عم ينزل");

    public static LocalText DownloadReady { get; } = new("The update is ready", "التحديث جاهز");

    /// <summary>{0} = the MB that are here, {1} = all of them.</summary>
    public static LocalText MegabytesOf { get; } = new("{0} of {1} MB", "{0} من {1} ميغابايت");

    public static LocalText DownloadStopped { get; } = new("The update did not finish downloading.", "لم يكتمل تنزيل التحديث.");

    /// <summary>{0} = one of the three below.</summary>
    public static LocalText TriesAgain { get; } = new("It tries again {0}.", "تُعاد المحاولة {0}.");

    /// <summary>{0} = the time, "08:00".</summary>
    public static LocalText TodayAt { get; } = new("today at {0}", "اليوم الساعة {0}");

    public static LocalText TomorrowAt { get; } = new("tomorrow at {0}", "غدًا الساعة {0}");

    /// <summary>{0} = the date, {1} = the time.</summary>
    public static LocalText DayAt { get; } = new("on {0} at {1}", "في {0} الساعة {1}");

    public static LocalText CheckLine { get; } = new("Check the internet or the VPN.", "تحقّق من الإنترنت أو الـ VPN.");

    public static LocalText Smaller { get; } = new("Make smaller", "تصغير");

    public static LocalText Larger { get; } = new("Show more", "عرض المزيد");

    /// <summary>"43%"; 100 only when everything is here.</summary>
    public static string Percent(long received, long total) =>
        string.Create(CultureInfo.InvariantCulture, $"{(total <= 0 ? 0 : Math.Clamp(received * 100 / total, 0, 100))}%");

    /// <summary>"187 of 421 MB".</summary>
    public static LocalText Megabytes(long received, long total)
    {
        string[] values = [Format(received), Format(total)];
        return new LocalText(
            MegabytesOf.Format(AppLanguage.English, [.. values]),
            MegabytesOf.Format(AppLanguage.Arabic, [.. values.Select(BidiText.Ltr)]));

        static string Format(long bytes) => (bytes / (1024 * 1024)).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>What did not work, when the server tries again, and what to check.</summary>
    public static LocalText NotFinished(UpdateStatusDto status, DateTime now)
    {
        return new LocalText(Text(AppLanguage.English), Text(AppLanguage.Arabic));

        string Text(AppLanguage language)
        {
            var parts = new List<string> { DownloadStopped.For(language) };
            if (status.NextCheckAt is { } next)
            {
                parts.Add(TriesAgain.Format(language, When(next, language)));
            }

            parts.Add((status.CheckError is "update_disk_full" ? DiskFull : CheckLine).For(language));
            return BidiText.FixNumbers(string.Join(' ', parts), language);
        }

        string When(DateTime next, AppLanguage language)
        {
            var day = DateOnly.FromDateTime(next.ToLocalTime());
            var today = DateOnly.FromDateTime(now);
            return day == today ? TodayAt.Format(language, DateText.Time(next))
                : day == today.AddDays(1) ? TomorrowAt.Format(language, DateText.Time(next))
                : DayAt.Format(language, DateText.ShortDate(day, language), DateText.Time(next));
        }
    }

    // Errors (update_...)

    public static LocalText Running { get; } = new(
        "The server is updating. Try again in a few minutes.", "الخادم قيد التحديث. أعد المحاولة بعد بضع دقائق.");

    public static LocalText Changed { get; } = new(
        "Another version is ready now. Check the button and press again.", "توجد نسخة أخرى جاهزة الآن. تحقّق من الزر واضغط من جديد.");

    public static LocalText NotApproved { get; } = new(
        "This version is not approved any more. Nothing was changed.", "لم تعد هذه النسخة معتمدة. لم يتغيّر شيء.");

    public static LocalText BadSwitch { get; } = new(
        "The update server gave no clear approval. Nothing was downloaded.",
        "لم يعطِ خادم التحديث موافقة واضحة. لم يُنزَّل شيء.");

    public static LocalText NoConnection { get; } = new(
        "No connection to the update server. Check the internet or the VPN.",
        "لا يوجد اتصال بخادم التحديث. تحقّق من الإنترنت أو الـ VPN.");

    public static LocalText NoKey { get; } = new(
        "This copy was made without update approval, so it cannot update by itself.",
        "أُنشئت هذه النسخة بدون اعتماد التحديثات، لذلك لا يمكن تحديثها تلقائيًا.");

    public static LocalText NotTrusted { get; } = new(
        "The update found is not approved for this system, so it was refused.",
        "التحديث الموجود غير معتمد لهذا النظام، لذلك رُفض.");

    public static LocalText BadFile { get; } = new(
        "The downloaded file is damaged. The next look downloads it again.",
        "الملف الذي تم تنزيله تالف. يُنزَّل من جديد في التحقق القادم.");

    public static LocalText DiskFull { get; } = new(
        "Not enough free space on the server PC.", "لا توجد مساحة كافية على جهاز الخادم.");

    public static LocalText Failed { get; } = new(
        "The update did not work. The details are in the update log on the server PC.",
        "لم ينجح التحديث. التفاصيل في سجل التحديث على جهاز الخادم.");

    /// <summary>The text of an <c>update_...</c> code from the status.</summary>
    public static LocalText ForCode(string? code) => code switch
    {
        "update_no_connection" => NoConnection,
        "update_no_key" => NoKey,
        "update_bad_signature" or "update_bad_manifest" or "update_other_product" or "update_not_newer" => NotTrusted,
        "update_bad_file" => BadFile,
        "update_disk_full" => DiskFull,
        "update_running" => Running,
        "update_changed" => Changed,
        "update_not_approved" => NotApproved,
        "update_bad_switch" => BadSwitch,
        _ => Failed,
    };

    public static LocalText ForOutcome(UpdateOutcomeKind outcome) => outcome switch
    {
        UpdateOutcomeKind.Succeeded => Succeeded,
        UpdateOutcomeKind.Cancelled => Cancelled,
        UpdateOutcomeKind.RolledBack => RolledBack,
        _ => RollbackFailed,
    };

    /// <summary>A text with the version in it, in both languages.</summary>
    public static LocalText With(LocalText text, string version) =>
        new(text.Format(AppLanguage.English, version), text.Format(AppLanguage.Arabic, BidiText.Ltr(version)));
}
