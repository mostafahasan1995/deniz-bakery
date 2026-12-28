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

    // Errors (update_...)

    public static LocalText Running { get; } = new(
        "The server is updating. Try again in a few minutes.", "الخادم قيد التحديث. أعد المحاولة بعد بضع دقائق.");

    public static LocalText Changed { get; } = new(
        "Another version is ready now. Check the button and press again.", "توجد نسخة أخرى جاهزة الآن. تحقّق من الزر واضغط من جديد.");

    public static LocalText OutsideHours { get; } = new(
        "The update button does not work at this hour. The manager can update at any hour from the settings.",
        "زر التحديث لا يعمل في هذه الساعة. يستطيع المدير التحديث في أي وقت من الإعدادات.");

    public static LocalText NotApproved { get; } = new(
        "This version is not approved any more. Nothing was changed.", "لم تعد هذه النسخة معتمدة. لم يتغيّر شيء.");

    public static LocalText BadSwitch { get; } = new(
        "The approval file (switch.json) at the first update address is missing or damaged. Nothing was downloaded.",
        "ملف الموافقة (switch.json) في عنوان التحديث الأول مفقود أو تالف. لم يُنزَّل شيء.");

    public static LocalText AddressInvalid { get; } = new(
        "Enter 1 to 5 addresses that start with https://, one per line, without a password in them.",
        "أدخل من 1 إلى 5 عناوين تبدأ بـ https://، كل عنوان في سطر، وبدون كلمة مرور فيها.");

    public static LocalText NoConnection { get; } = new(
        "No connection to the update address. Nothing was downloaded. The server PC may need another internet line.",
        "لا يوجد اتصال بعنوان التحديث. لم يُنزَّل شيء. قد يحتاج جهاز الخادم إلى خط إنترنت آخر.");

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
        "update_outside_hours" => OutsideHours,
        "update_not_approved" => NotApproved,
        "update_bad_switch" => BadSwitch,
        "update_address_invalid" => AddressInvalid,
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
