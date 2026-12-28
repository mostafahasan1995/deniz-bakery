using System.Windows;
using System.Windows.Controls;
using Gym.Admin.Controls;
using Gym.Admin.Logic;
using Gym.Client;
using Gym.Contracts;
using Gym.UI;
using Gym.UI.Shell;
using Gym.UI.Updates;

namespace Gym.Admin.Pages;

public static class UpdatesText
{
    public static LocalText Title { get; } = new("Updates", "التحديثات");

    public static LocalText CheckNow { get; } = new("Check now", "تحقّق الآن");

    public static LocalText Checking { get; } = new("Checking and downloading…", "جارٍ التحقق والتنزيل…");

    /// <summary>{0} = the version, here and below.</summary>
    public static LocalText Installed { get; } = new("Installed version: {0}", "النسخة المثبّتة: {0}");

    public static LocalText UpToDate { get; } = new("No newer version is ready.", "لا توجد نسخة أحدث جاهزة.");

    public static LocalText Ready { get; } = new("Version {0} is ready. Press the update button in the menu.", "النسخة {0} جاهزة. اضغط زر التحديث في القائمة.");

    /// <summary>A newer release is out, but the owner's switch is off.</summary>
    public static LocalText NotApproved { get; } = new(
        "Version {0} is out, but not approved yet. It cannot be installed now.",
        "صدرت النسخة {0}، لكن لم تتم الموافقة عليها بعد. لا يمكن تثبيتها الآن.");

    /// <summary>Outside the hours of the button: {1} to {2}.</summary>
    public static LocalText ReadyLater { get; } = new(
        "Version {0} is ready. The update button shows from {1} to {2}.", "النسخة {0} جاهزة. يظهر زر التحديث من {1} إلى {2}.");

    public static LocalText AnyHourHint { get; } = new(
        "Works at any hour, for example on a holiday. The gym's programs close for some minutes.",
        "يعمل في أي وقت، مثلًا في يوم عطلة. تُغلق برامج النادي بضع دقائق.");

    public static LocalText AnyHourConfirm { get; } = new(
        "The gym's programs close for some minutes, on the server first and then on every PC, and open again by themselves. All data and settings stay.",
        "تُغلق برامج النادي بضع دقائق، على الخادم أولًا ثم على كل جهاز، وتُفتح من جديد تلقائيًا. تبقى كل البيانات والإعدادات.");

    public static LocalText LastCheck { get; } = new("Last check: {0}", "آخر تحقّق: {0}");

    public static LocalText CheckWorked { get; } = new("It worked.", "تم بنجاح.");

    public static LocalText NeverChecked { get; } = new("Not checked yet.", "لم يتم التحقق بعد.");

    /// <summary>{0} = the date and time of the last update.</summary>
    public static LocalText LastUpdate { get; } = new("Last update, {0}:", "آخر تحديث، {0}:");

    public static LocalText Time { get; } = new("Look for a new version at", "البحث عن نسخة جديدة الساعة");

    public static LocalText SecondTime { get; } = new("If that fails, again at", "عند الفشل مرة أخرى الساعة");

    public static LocalText ButtonFrom { get; } = new("The button shows from", "يظهر الزر من");

    public static LocalText ButtonUntil { get; } = new("Until", "حتى");

    public static LocalText HoursHint { get; } = new(
        "The server PC's time. The same time twice: always. Nothing is installed without a press.",
        "بتوقيت جهاز الخادم. الوقت نفسه مرتين: دائمًا. لا يُثبَّت شيء بدون ضغط الزر.");

    public static LocalText Addresses { get; } = new("Update addresses", "عناوين التحديث");

    public static LocalText AddressesHint { get; } = new(
        "One per line, tried in this order. The first one also decides whether anything is downloaded. Only versions approved for this system are accepted.",
        "عنوان في كل سطر، وتُجرَّب بهذا الترتيب. الأول يقرّر أيضًا هل يُنزَّل أي شيء. تُقبل فقط النسخ المعتمدة لهذا النظام.");

    public static LocalText UseDefault { get; } = new("Use the default addresses", "العناوين الافتراضية");
}

/// <summary>The "Updates" card of the settings (permission <c>settings</c>, like the page).</summary>
public partial class UpdatesCard : UserControl
{
    private PageContext? context;
    private UpdateStatusDto? status;
    private UpdateSettingsDto? settings;
    private bool following;

    public UpdatesCard()
    {
        InitializeComponent();
    }

    public async Task LoadAsync(PageContext page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        context = page;
        try
        {
            settings = await page.Api.GetUpdateSettingsAsync(ct).ConfigureAwait(true);
            status = await page.Api.GetUpdateStatusAsync(ct).ConfigureAwait(true);
        }
        catch (GymApiException)
        {
            // An older server, or no answer: the rest of the page stays usable.
            Visibility = Visibility.Collapsed;
            return;
        }

        Visibility = Visibility.Visible;
        FillForm();
        ShowStatus();
        if (status.IsChecking)
        {
            await FollowCheckAsync(ct).ConfigureAwait(true);
        }
    }

    public void ApplyLanguage()
    {
        ShowStatus();
        AddressField.Error = null;
    }

    private void FillForm()
    {
        if (settings is not { } s)
        {
            return;
        }

        FillTimes(TimeBox, s.Time);
        FillTimes(SecondBox, s.SecondTime);
        FillTimes(FromBox, s.ButtonFrom);
        FillTimes(UntilBox, s.ButtonUntil);
        AddressBox.Text = string.Join(Environment.NewLine, s.Addresses);
        AddressField.Error = null;
    }

    private static void FillTimes(ComboBox box, TimeOnly time)
    {
        var times = BackupTimes.Choices(time).Select(t => new Choice(t, BackupTimes.Format(t))).ToList();
        box.ItemsSource = times;
        box.SelectedItem = times.First(c => Equals(c.Value, new TimeOnly(time.Hour, time.Minute)));
    }

    private void ShowStatus()
    {
        if (status is not { } s || context is null)
        {
            return;
        }

        var language = context.Language;
        CheckButton.IsEnabled = s.IsOn && !s.IsChecking && !s.IsInstalling;
        VersionText.Text = UpdateText.With(UpdatesText.Installed, s.CurrentVersion).For(language);
        StateText.Text = !s.IsOn ? UpdateText.NoKey.For(language)
            : s.IsInstalling ? UpdateText.Updating.For(language)
            : s.IsChecking ? UpdatesText.Checking.For(language)
            : s.NotApprovedVersion is { } waiting ? UpdateText.With(UpdatesText.NotApproved, waiting).For(language)
            : s.AvailableVersion is not { } version ? UpdatesText.UpToDate.For(language)
            : s.IsOutsideHours && settings is { } hours ? ReadyLater(version, hours).For(language)
            : UpdateText.With(UpdatesText.Ready, version).For(language);
        AnyHourPanel.Visibility = s is { IsOn: true, IsInstalling: false, AvailableVersion: not null }
                                  && context.Session.Access.Allows(PermissionNames.SystemUpdate) && context.Session.Access.Allows(PermissionNames.Settings)
            ? Visibility.Visible : Visibility.Collapsed;
        AnyHourButton.Content = UpdateText.ConfirmButton.For(language);
        CheckText.Text = s.LastCheckAt is { } at
            ? BidiText.FixNumbers(UpdatesText.LastCheck.Format(language, DateText.DateAndTime(at, language)), language)
              + " · " + (s.CheckError is { } error ? UpdateText.ForCode(error) : UpdatesText.CheckWorked).For(language)
            : UpdatesText.NeverChecked.For(language);
        ResultText.Text = s.LastResult is { } last
            ? BidiText.FixNumbers(UpdatesText.LastUpdate.Format(language, DateText.DateAndTime(last.At, language)), language)
              + " " + UpdateText.With(UpdateText.ForOutcome(last.Outcome), last.To).For(language)
              + (last.ErrorCode is "update_disk_full" ? " " + UpdateText.DiskFull.For(language) : "")
            : "";
        ResultText.Visibility = ResultText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static LocalText ReadyLater(string version, UpdateSettingsDto hours)
    {
        string[] values = [version, BackupTimes.Format(hours.ButtonFrom), BackupTimes.Format(hours.ButtonUntil)];
        return new LocalText(
            UpdatesText.ReadyLater.Format(AppLanguage.English, [.. values]),
            UpdatesText.ReadyLater.Format(AppLanguage.Arabic, [.. values.Select(BidiText.Ltr)]));
    }

    private async void OnAnyHourClick(object sender, RoutedEventArgs e) => await PressAnyHourAsync().ConfigureAwait(true);

    /// <summary>The manager's button: asks once, then the server does the rest at whatever hour it is.</summary>
    internal async Task PressAnyHourAsync()
    {
        if (context is not { } page || status is not { AvailableVersion: { } version, IsInstalling: false })
        {
            return;
        }

        await page.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = UpdateText.With(UpdateText.ConfirmTitle, version),
            Message = UpdatesText.AnyHourConfirm,
            PrimaryText = UpdateText.ConfirmButton,
            SecondaryText = CommonText.Cancel,
            Tone = DialogTone.Gold,
            OnPrimary = async () =>
            {
                try
                {
                    status = await page.Api.StartUpdateAtAnyHourAsync(new StartUpdateRequest(version)).ConfigureAwait(true);
                }
                catch (GymApiException ex) when (ex.Code is "update_changed" or "update_running" or "update_not_approved")
                {
                    page.Ui.ShowError(ex);
                    status = await page.Api.GetUpdateStatusAsync().ConfigureAwait(true);
                }

                ShowStatus();
                return true;
            },
        }).ConfigureAwait(true);
        await page.RefreshUpdateAsync().ConfigureAwait(true);
    }

    private async void OnCheckClick(object sender, RoutedEventArgs e)
    {
        if (context is not { } page)
        {
            return;
        }

        CheckButton.IsEnabled = false;
        try
        {
            status = await page.Api.CheckForUpdateAsync().ConfigureAwait(true);
            ShowStatus();
            await FollowCheckAsync(CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is GymApiException or System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            page.Ui.ShowError(ex);
            ShowStatus();
        }
    }

    /// <summary>A check can download both setups: asks every 2 seconds until it is over, while the page is on screen.</summary>
    private async Task FollowCheckAsync(CancellationToken ct)
    {
        if (following || context is not { } page)
        {
            return;
        }

        following = true;
        try
        {
            while (status is { IsChecking: true } && !page.IsSample && IsVisible)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), ct).ConfigureAwait(true);
                status = await page.Api.GetUpdateStatusAsync(ct).ConfigureAwait(true);
                ShowStatus();
            }
        }
        finally
        {
            following = false;
        }
    }

    private async void OnSaveClick(object sender, RoutedEventArgs e)
    {
        if (context is not { } page || TimeBox.SelectedItem is not Choice { Value: TimeOnly time }
            || SecondBox.SelectedItem is not Choice { Value: TimeOnly second }
            || FromBox.SelectedItem is not Choice { Value: TimeOnly from } || UntilBox.SelectedItem is not Choice { Value: TimeOnly until })
        {
            return;
        }

        SaveButton.IsEnabled = false;
        AddressField.Error = null;
        try
        {
            var addresses = AddressBox.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            settings = await page.Api.SaveUpdateSettingsAsync(new SaveUpdateSettingsRequest(time, addresses, from, until, second)).ConfigureAwait(true);
            FillForm();
            page.Ui.Toast(CommonText.SettingsSaved);
            status = await page.Api.GetUpdateStatusAsync().ConfigureAwait(true);
            ShowStatus();
            await page.RefreshUpdateAsync().ConfigureAwait(true);
        }
        catch (GymApiException ex) when (ex.Code == "update_address_invalid")
        {
            AddressField.Error = UpdateText.AddressInvalid.For(page.Language);
        }
        catch (Exception ex) when (ex is GymApiException or System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            page.Ui.ShowError(ex);
        }
        finally
        {
            SaveButton.IsEnabled = true;
        }
    }

    private void OnDefaultClick(object sender, RoutedEventArgs e)
    {
        if (settings is { } s)
        {
            AddressBox.Text = string.Join(Environment.NewLine, s.DefaultAddresses);
        }
    }
}
